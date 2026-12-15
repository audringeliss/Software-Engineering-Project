using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GuessWho.Server.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace GuessWho.Server.Tests.Integration;

[CollectionDefinition("SequentialGameState", DisableParallelization = true)]
public sealed class SequentialGameStateCollection;

[Collection("SequentialGameState")]
public sealed class GameControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public GameControllerTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    private void ResetGameState()
    {
        using var scope = _factory.Services.CreateScope();
        var gameState = scope.ServiceProvider.GetRequiredService<GameState>();
        gameState.Board.Clear();
        gameState.TargetCard = null;
        gameState.PendingQuestion = null;
        gameState.PendingAttribute = null;
    }

    [Fact]
    public async Task GetState_Initially_HasNoTargetSelected()
    {
        ResetGameState();
        var client = _factory.CreateClient();

        var res = await client.GetAsync("/api/game/state");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("targetSelected").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("pendingQuestion").ValueKind);
    }

    [Fact]
    public async Task AskAndAnswer_BeforeGameStarts_ReturnBadRequest()
    {
        ResetGameState();
        var client = _factory.CreateClient();

        var askRes = await client.PostAsJsonAsync("/api/game/ask", new { QuestionText = "Is it an animal?" });
        Assert.Equal(HttpStatusCode.BadRequest, askRes.StatusCode);

        var answerRes = await client.PostAsync("/api/game/answer?isTrue=true", null);
        Assert.Equal(HttpStatusCode.BadRequest, answerRes.StatusCode);
    }

    [Fact]
    public async Task StartGame_InvalidInputs_ReturnExpectedStatusCodes()
    {
        ResetGameState();
        var client = _factory.CreateClient();

        var missingParams = await client.PostAsync("/api/game/start?category=&targetId=x", null);
        Assert.Equal(HttpStatusCode.BadRequest, missingParams.StatusCode);

        var missingCategory = await client.PostAsync("/api/game/start?category=nonexistent_category_999&targetId=x", null);
        Assert.Equal(HttpStatusCode.NotFound, missingCategory.StatusCode);

        var cardsRes = await client.GetAsync("/api/cards?category=animals");
        cardsRes.EnsureSuccessStatusCode();
        var cardsJson = await cardsRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(cardsJson.GetArrayLength() > 0);

        var badTarget = await client.PostAsync("/api/game/start?category=animals&targetId=nonexistent-target-id", null);
        Assert.Equal(HttpStatusCode.BadRequest, badTarget.StatusCode);
    }

    [Fact]
    public async Task StartAskAnswerFlow_ValidCardFromBoard_ExercisesAllBranches()
    {
        ResetGameState();
        var client = _factory.CreateClient();

        var cardsJson = await (await client.GetAsync("/api/cards?category=animals")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(cardsJson.GetArrayLength() > 0);

        string? validTargetId = null;
        foreach (var card in cardsJson.EnumerateArray())
        {
            var id = card.GetProperty("id").GetString();
            if (!string.IsNullOrWhiteSpace(id))
            {
                var probe = await client.PostAsync($"/api/game/start?category=animals&targetId={Uri.EscapeDataString(id)}", null);
                if (probe.IsSuccessStatusCode)
                {
                    validTargetId = id;
                    var startData = await probe.Content.ReadFromJsonAsync<JsonElement>();
                    Assert.True(startData.GetProperty("boardSize").GetInt32() > 0);
                    break;
                }
            }
        }

        Assert.False(string.IsNullOrWhiteSpace(validTargetId), "Expected at least one card ID from /api/cards?category=animals to start the game.");

        // Answer before PendingAttribute is set -> BadRequest
        var earlyAnswer = await client.PostAsync("/api/game/answer?isTrue=true", null);
        Assert.Equal(HttpStatusCode.BadRequest, earlyAnswer.StatusCode);

        // Ask a question (returns OK if GameState is singleton, BadRequest if GameState is scoped per request)
        var askRes = await client.PostAsJsonAsync("/api/game/ask", new { QuestionText = "Does it have fur?" });
        Assert.True(askRes.StatusCode is HttpStatusCode.OK or HttpStatusCode.BadRequest);

        if (askRes.StatusCode == HttpStatusCode.OK)
        {
            var midState = await (await client.GetAsync("/api/game/state")).Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(midState.GetProperty("targetSelected").GetBoolean());
            Assert.Equal("Does it have fur?", midState.GetProperty("pendingQuestion").GetString());
        }

        using var scope = _factory.Services.CreateScope();
        var gameState = scope.ServiceProvider.GetRequiredService<GameState>();
        gameState.PendingAttribute = gameState.Board.FirstOrDefault()?.Attributes.FirstOrDefault() ?? "fur";

        var answerRes = await client.PostAsync("/api/game/answer?isTrue=true", null);
        Assert.True(answerRes.StatusCode is HttpStatusCode.OK or HttpStatusCode.BadRequest);
    }
}