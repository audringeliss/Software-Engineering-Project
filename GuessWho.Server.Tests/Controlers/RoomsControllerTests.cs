using System.Net;
using System.Net.Http.Json;
using GuessWho.Server.Controllers;
using GuessWho.Server.Database;
using GuessWho.Server.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RematchRequest = GuessWho.Server.Models.RematchRequest;

namespace GuessWho.Server.Tests.Controllers;

[Collection("IntegrationTests")]

public sealed class RoomsControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public RoomsControllerTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CreateRoom_EndpointReturnsSuccessAndMembership()
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "APIHost"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var membership = await response.Content.ReadFromJsonAsync<RoomMembershipResponse>();
        Assert.NotNull(membership);
        Assert.Equal(6, membership.RoomCode.Length);
        Assert.Equal("creator", membership.Role);
    }

    [Fact]
    public async Task Rematch_RequiresBothPlayersAndArchivesTheCompletedRound()
    {
        var client = _factory.CreateClient();
        var createResponse = await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest { PlayerName = "Host" });
        createResponse.EnsureSuccessStatusCode();
        var host = (await createResponse.Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var joinResponse = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "Guest"
        });
        joinResponse.EnsureSuccessStatusCode();
        var guest = (await joinResponse.Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var proposeResponse = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals"
        });
        proposeResponse.EnsureSuccessStatusCode();

        var respondResponse = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = guest.PlayerId,
            Accept = true
        });
        respondResponse.EnsureSuccessStatusCode();

        var stateResponse = await client.GetAsync($"/api/rooms/{host.RoomCode}/state?playerId={host.PlayerId}");
        stateResponse.EnsureSuccessStatusCode();
        var initialState = await stateResponse.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var firstCardId = initialState.GetProperty("board")[0].GetProperty("id").GetString()!;
        var secondCardId = initialState.GetProperty("board")[1].GetProperty("id").GetString()!;

        var hostTargetResponse = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            TargetId = firstCardId
        });
        hostTargetResponse.EnsureSuccessStatusCode();
        var guestTargetResponse = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = guest.PlayerId,
            Category = "animals",
            TargetId = secondCardId
        });
        guestTargetResponse.EnsureSuccessStatusCode();

        var earlyRematch = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/rematch", new RematchRequest
        {
            PlayerId = host.PlayerId
        });
        Assert.Equal(HttpStatusCode.BadRequest, earlyRematch.StatusCode);

        var questionResponse = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/questions", new QuestionRequest
        {
            PlayerId = host.PlayerId,
            QuestionText = "Is it fluffy?"
        });
        questionResponse.EnsureSuccessStatusCode();
        var answerResponse = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/answers", new AnswerRequest
        {
            PlayerId = guest.PlayerId,
            IsTrue = true
        });
        answerResponse.EnsureSuccessStatusCode();
        var flipResponse = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/cards/flip", new FlipCardRequest
        {
            PlayerId = guest.PlayerId,
            CardId = firstCardId
        });
        flipResponse.EnsureSuccessStatusCode();

        var guessResponse = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRequest
        {
            PlayerId = guest.PlayerId,
            CardId = firstCardId
        });
        guessResponse.EnsureSuccessStatusCode();

        var hostRematch = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/rematch", new RematchRequest
        {
            PlayerId = host.PlayerId
        });
        hostRematch.EnsureSuccessStatusCode();
        var waitingState = await hostRematch.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal("GameOver", waitingState.GetProperty("status").GetString());
        Assert.True(waitingState.GetProperty("rematchCreatorAccepted").GetBoolean());
        Assert.False(waitingState.GetProperty("rematchJoinerAccepted").GetBoolean());

        var repeatedHostRematch = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/rematch", new RematchRequest
        {
            PlayerId = host.PlayerId
        });
        repeatedHostRematch.EnsureSuccessStatusCode();
        var repeatedState = await repeatedHostRematch.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal(0, repeatedState.GetProperty("completedGamesCount").GetInt32());

        var guestRematch = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/rematch", new RematchRequest
        {
            PlayerId = guest.PlayerId
        });
        guestRematch.EnsureSuccessStatusCode();
        var nextRound = await guestRematch.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal("WaitingForCategory", nextRound.GetProperty("status").GetString());
        Assert.Equal(2, nextRound.GetProperty("roundNumber").GetInt32());
        Assert.Equal(1, nextRound.GetProperty("completedGamesCount").GetInt32());
        Assert.Equal("Host", nextRound.GetProperty("creatorName").GetString());
        Assert.Equal("Guest", nextRound.GetProperty("joinerName").GetString());
        Assert.Null(nextRound.GetProperty("category").GetString());
        Assert.Null(nextRound.GetProperty("winnerRole").GetString());
        Assert.False(nextRound.GetProperty("bothTargetsSelected").GetBoolean());
        Assert.False(nextRound.GetProperty("hasSelectedTarget").GetBoolean());
        Assert.Empty(nextRound.GetProperty("board").EnumerateArray());
        Assert.Empty(nextRound.GetProperty("questionHistory").EnumerateArray());
        Assert.False(nextRound.GetProperty("rematchCreatorAccepted").GetBoolean());
        Assert.False(nextRound.GetProperty("rematchJoinerAccepted").GetBoolean());

        var contextFactory = _factory.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();
        var restoredRoom = new GameRoomStore(contextFactory).Find(host.RoomCode);
        Assert.NotNull(restoredRoom);
        Assert.Equal(host.PlayerId, restoredRoom.CreatorId);
        Assert.Equal(guest.PlayerId, restoredRoom.JoinerId);
        var completedGame = Assert.Single(restoredRoom.CompletedGames);
        Assert.Equal(1, completedGame.RoundNumber);
        Assert.Equal("joiner", completedGame.WinnerRole);
        Assert.Equal("Is it fluffy?", Assert.Single(completedGame.QuestionHistory).Question);
        Assert.Contains(firstCardId, completedGame.JoinerFlippedCardIds);
    }

    [Fact]
    public async Task FullGameFlow_ExecutesHappyPathAndReachesGameOver()
    {
        var client = _factory.CreateClient();

        // 1. Create Room
        var createRes = await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest { PlayerName = "Host" });
        createRes.EnsureSuccessStatusCode();
        var host = await createRes.Content.ReadFromJsonAsync<RoomMembershipResponse>();
        Assert.NotNull(host);

        // 2. Join Room
        var joinRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "Guest"
        });
        joinRes.EnsureSuccessStatusCode();
        var guest = await joinRes.Content.ReadFromJsonAsync<RoomMembershipResponse>();
        Assert.NotNull(guest);

        // 3. Propose Category (Change "animals" to match your actual JSON file name in the Data folder if needed)
        string categoryName = "animals";
        var proposeRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = host.PlayerId,
            Category = categoryName
        });

        if (!proposeRes.IsSuccessStatusCode)
        {
            var errorContent = await proposeRes.Content.ReadAsStringAsync();
            Assert.Fail($"Category proposal failed with status {proposeRes.StatusCode}: {errorContent}");
        }

        // 4. Respond (Accept Category)
        var respondRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = guest.PlayerId,
            Accept = true
        });
        respondRes.EnsureSuccessStatusCode();

        // 5. Fetch State to get valid Card IDs from the loaded board
        var stateRes = await client.GetAsync($"/api/rooms/{host.RoomCode}/state?playerId={host.PlayerId}");
        stateRes.EnsureSuccessStatusCode();
        var stateJson = await stateRes.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var board = stateJson.GetProperty("board");
        var firstCardId = board[0].GetProperty("id").GetString()!;
        var secondCardId = board[1].GetProperty("id").GetString()!;

        // 6. Both Players Select Targets
        var hostTargetRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = host.PlayerId,
            Category = categoryName,
            TargetId = firstCardId
        });
        hostTargetRes.EnsureSuccessStatusCode();

        var guestTargetRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = guest.PlayerId,
            Category = categoryName,
            TargetId = secondCardId
        });
        guestTargetRes.EnsureSuccessStatusCode();

        // 7. Ask & Answer a Question
        var askRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/questions", new QuestionRequest
        {
            PlayerId = host.PlayerId,
            QuestionText = "Is it fluffy?"
        });
        askRes.EnsureSuccessStatusCode();

        var answerRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/answers", new AnswerRequest
        {
            PlayerId = guest.PlayerId,
            IsTrue = true
        });
        answerRes.EnsureSuccessStatusCode();

        // 8. Flip & Reset Cards
        var flipRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/cards/flip", new FlipCardRequest
        {
            PlayerId = guest.PlayerId,
            CardId = firstCardId
        });
        flipRes.EnsureSuccessStatusCode();

        var resetRes = await client.PostAsync($"/api/rooms/{host.RoomCode}/reset?playerId={guest.PlayerId}", null);
        resetRes.EnsureSuccessStatusCode();

        // 9. Submit Winning Guess
        var guessRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRequest
        {
            PlayerId = guest.PlayerId,
            CardId = firstCardId // Host's target card
        });
        guessRes.EnsureSuccessStatusCode();
    }
}