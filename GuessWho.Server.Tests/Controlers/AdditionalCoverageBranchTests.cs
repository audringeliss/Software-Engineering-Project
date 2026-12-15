using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using GuessWho.Server.Controllers;
using GuessWho.Server.Models;
using GuessWho.Server.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace GuessWho.Server.Tests.Controllers;

[Collection("IntegrationTests")]
public sealed class AdditionalCoverageBranchTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public AdditionalCoverageBranchTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GameController_AllValidationAndHappyPaths_CoverBranches()
    {
        var state = new GameState();
        using var scope = _factory.Services.CreateScope();
        var loader = scope.ServiceProvider.GetRequiredService<CardDataLoader>();
        var controller = new GameController(state, loader);

        // Not started checks
        Assert.IsType<BadRequestObjectResult>(controller.AskQuestion(new QuestionRequest("Q?", "furry", DateTime.UtcNow)));
        Assert.IsType<BadRequestObjectResult>(controller.AnswerQuestion(true));

        // Missing query params
        Assert.IsType<BadRequestObjectResult>(await controller.StartGame("", "c1"));
        Assert.IsType<BadRequestObjectResult>(await controller.StartGame("animals", ""));

        // Empty/unknown category
        Assert.IsType<NotFoundObjectResult>(await controller.StartGame("nonexistent_category_xyz", "c1"));

        // Valid category, invalid target card
        var cards = await loader.GetCategoryCardsAsync("animals");
        Assert.NotEmpty(cards);
        Assert.IsType<BadRequestObjectResult>(await controller.StartGame("animals", "non-existent-target-id"));

        // Valid start
        var startOk = Assert.IsType<OkObjectResult>(await controller.StartGame("animals", cards[0].Id));
        Assert.NotNull(startOk.Value);

        // Answer without PendingAttribute
        Assert.IsType<BadRequestObjectResult>(controller.AnswerQuestion(true));

        // Ask question and answer with PendingAttribute set
        var attr = cards[0].Attributes.FirstOrDefault() ?? "furry";
        Assert.IsType<OkObjectResult>(controller.AskQuestion(new QuestionRequest("Is it aquatic?", attr, DateTime.UtcNow)));
        state.PendingAttribute = attr;
        Assert.IsType<OkObjectResult>(controller.AnswerQuestion(true));

        // GetGameState
        var stateRes = Assert.IsType<OkObjectResult>(controller.GetGameState());
        Assert.NotNull(stateRes.Value);
    }

    [Fact]
    public void CardsController_CategoriesAndGetCards_CoverValidationAndNotFoundBranches()
    {
        var controller = new CardsController();

        var categoriesResult = controller.GetCategories();
        Assert.True(categoriesResult is OkObjectResult or ObjectResult);

        Assert.IsType<BadRequestObjectResult>(controller.GetCards(""));
        Assert.IsType<BadRequestObjectResult>(controller.GetCards("   "));
        Assert.IsType<NotFoundObjectResult>(controller.GetCards("definitely_missing_category_12345"));
    }

    [Fact]
    public async Task PlayerStatsController_UnauthorizedAndAuthenticated_CoverBranches()
    {
        using var scope = _factory.Services.CreateScope();
        var statsService = scope.ServiceProvider.GetRequiredService<IPlayerStatsService>();
        var controller = new PlayerStatsController(statsService)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };

        var unauthResult = await controller.GetMyStats(CancellationToken.None);
        Assert.IsType<UnauthorizedResult>(unauthResult.Result);

        controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(
            new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "999999") }, "TestAuth"));

        var okResult = await controller.GetMyStats(CancellationToken.None);
        var okObject = Assert.IsType<OkObjectResult>(okResult.Result);
        var stats = Assert.IsType<PlayerStatsResponse>(okObject.Value);
        Assert.Equal(0, stats.GamesPlayed);
        Assert.Equal(0, stats.WinRate);
    }

    [Fact]
    public async Task MysteryDetective_ThreePlayersWithQuestionsAndBonus_ExercisesBonusAndWinnerLogic()
    {
        var client = _factory.CreateClient();

        var p1 = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "Alpha",
            MaxPlayers = 3,
            GameMode = "MysteryDetective"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p2 = (await (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "Beta"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p3 = (await (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "Gamma"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = p1.PlayerId,
            Category = "animals"
        })).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = p2.PlayerId,
            Accept = true
        })).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = p3.PlayerId,
            Accept = true
        })).EnsureSuccessStatusCode();

        var state = await (await client.GetAsync($"/api/rooms/{p1.RoomCode}/state?playerId={p1.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var board = state.GetProperty("board");
        var t1 = board[0].GetProperty("id").GetString()!;
        var t2 = board[1].GetProperty("id").GetString()!;
        var t3 = board[2].GetProperty("id").GetString()!;

        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = p1.PlayerId,
            Category = "animals",
            TargetId = t1
        })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = p2.PlayerId,
            Category = "animals",
            TargetId = t2
        })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = p3.PlayerId,
            Category = "animals",
            TargetId = t3
        })).EnsureSuccessStatusCode();

        // Ask 1 question so question history is non-empty and within bonus threshold (<= 4)
        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/questions", new AskRoomQuestionRequest
        {
            PlayerId = p1.PlayerId,
            QuestionText = "Does it live on land?"
        })).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/answers", new AnswerRoomQuestionRequest
        {
            PlayerId = p2.PlayerId,
            IsTrue = true
        })).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/answers", new AnswerRoomQuestionRequest
        {
            PlayerId = p3.PlayerId,
            IsTrue = false
        })).EnsureSuccessStatusCode();

        // Advance turns to p1 and make a correct guess to trigger bonus points
        var afterQ = await (await client.GetAsync($"/api/rooms/{p1.RoomCode}/state?playerId={p1.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var turnId = afterQ.GetProperty("currentTurnPlayerId").GetString()!;
        var targetId = turnId == p1.PlayerId ? p2.PlayerId : (turnId == p2.PlayerId ? p3.PlayerId : p1.PlayerId);
        var targetCard = targetId == p1.PlayerId ? t1 : (targetId == p2.PlayerId ? t2 : t3);

        var guessRes = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/guess", new GuessRoomCardRequest
        {
            PlayerId = turnId,
            TargetPlayerId = targetId,
            CardId = targetCard
        });
        guessRes.EnsureSuccessStatusCode();
        var guessJson = await guessRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(guessJson.GetProperty("myScore").GetDouble() >= 1d);
    }
}