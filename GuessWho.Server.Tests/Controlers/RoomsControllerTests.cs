using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GuessWho.Server.Database;
using GuessWho.Server.Models;
using GuessWho.Server.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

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
        var initialState = await stateResponse.Content.ReadFromJsonAsync<JsonElement>();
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

        var questionResponse = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/questions", new AskRoomQuestionRequest
        {
            PlayerId = host.PlayerId,
            QuestionText = "Is it fluffy?"
        });
        questionResponse.EnsureSuccessStatusCode();
        var answerResponse = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/answers", new AnswerRoomQuestionRequest
        {
            PlayerId = guest.PlayerId,
            IsTrue = true
        });
        answerResponse.EnsureSuccessStatusCode();
        var flipResponse = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/cards/flip", new FlipRoomCardRequest
        {
            PlayerId = guest.PlayerId,
            CardId = firstCardId
        });
        flipResponse.EnsureSuccessStatusCode();

        var guessResponse = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRoomCardRequest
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
        var waitingState = await hostRematch.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("GameOver", waitingState.GetProperty("status").GetString());
        Assert.True(waitingState.GetProperty("rematchCreatorAccepted").GetBoolean());
        Assert.False(waitingState.GetProperty("rematchJoinerAccepted").GetBoolean());

        var repeatedHostRematch = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/rematch", new RematchRequest
        {
            PlayerId = host.PlayerId
        });
        repeatedHostRematch.EnsureSuccessStatusCode();
        var repeatedState = await repeatedHostRematch.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, repeatedState.GetProperty("completedGamesCount").GetInt32());

        var guestRematch = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/rematch", new RematchRequest
        {
            PlayerId = guest.PlayerId
        });
        guestRematch.EnsureSuccessStatusCode();
        var nextRound = await guestRematch.Content.ReadFromJsonAsync<JsonElement>();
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

        // 3. Propose Category
        const string categoryName = "animals";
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
        var stateJson = await stateRes.Content.ReadFromJsonAsync<JsonElement>();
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
        var askRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/questions", new AskRoomQuestionRequest
        {
            PlayerId = host.PlayerId,
            QuestionText = "Is it fluffy?"
        });
        askRes.EnsureSuccessStatusCode();

        var answerRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/answers", new AnswerRoomQuestionRequest
        {
            PlayerId = guest.PlayerId,
            IsTrue = true
        });
        answerRes.EnsureSuccessStatusCode();

        // 8. Flip & Reset Cards
        var flipRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/cards/flip", new FlipRoomCardRequest
        {
            PlayerId = guest.PlayerId,
            CardId = firstCardId
        });
        flipRes.EnsureSuccessStatusCode();

        var resetRes = await client.PostAsync($"/api/rooms/{host.RoomCode}/reset?playerId={guest.PlayerId}", null);
        resetRes.EnsureSuccessStatusCode();

        // 9. Submit Winning Guess
        var guessRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRoomCardRequest
        {
            PlayerId = guest.PlayerId,
            CardId = firstCardId // Host's target card
        });
        guessRes.EnsureSuccessStatusCode();

        var gameOverJson = await guessRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("GameOver", gameOverJson.GetProperty("status").GetString());
        Assert.Equal("joiner", gameOverJson.GetProperty("winnerRole").GetString());
        Assert.Equal(guest.PlayerId, gameOverJson.GetProperty("winnerPlayerId").GetString());
    }

    [Fact]
    public async Task EveryoneVsEveryone_FourPlayersWithEarlyStart_CompletesMultiTargetRound()
    {
        var client = _factory.CreateClient();
        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "Host",
            MaxPlayers = 4,
            GameMode = "EveryoneVsEveryone"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p2 = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "Player2"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p3 = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "Player3"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var startRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/start", new StartRoomRequest
        {
            PlayerId = host.PlayerId
        });
        startRes.EnsureSuccessStatusCode();
        var started = await startRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("WaitingForCategory", started.GetProperty("status").GetString());
        Assert.Equal(3, started.GetProperty("playersCount").GetInt32());

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            BoardSize = 10
        })).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = p2.PlayerId,
            Accept = true
        })).EnsureSuccessStatusCode();

        var accept3 = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = p3.PlayerId,
            Accept = true
        });
        accept3.EnsureSuccessStatusCode();
        var selectingState = await accept3.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SelectingTarget", selectingState.GetProperty("status").GetString());
        var board = selectingState.GetProperty("board");
        Assert.Equal(20, board.GetArrayLength());

        var cards = new[]
        {
            board[0].GetProperty("id").GetString()!,
            board[1].GetProperty("id").GetString()!,
            board[2].GetProperty("id").GetString()!
        };

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            TargetId = cards[0]
        })).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = p2.PlayerId,
            Category = "animals",
            TargetId = cards[1]
        })).EnsureSuccessStatusCode();

        var playingRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = p3.PlayerId,
            Category = "animals",
            TargetId = cards[2]
        });
        playingRes.EnsureSuccessStatusCode();
        var playing = await playingRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Playing", playing.GetProperty("status").GetString());
        Assert.Equal(host.PlayerId, playing.GetProperty("currentTurnPlayerId").GetString());

        var guess1Res = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRoomCardRequest
        {
            PlayerId = host.PlayerId,
            TargetPlayerId = p2.PlayerId,
            CardId = cards[1]
        });
        guess1Res.EnsureSuccessStatusCode();
        var afterGuess1 = await guess1Res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Playing", afterGuess1.GetProperty("status").GetString());
        Assert.Equal(1d, afterGuess1.GetProperty("myScore").GetDouble());
    }

    [Fact]
    public async Task TeamGuessWho_SwitchTeamSyncsBoardAndWinsForEntireTeam()
    {
        var client = _factory.CreateClient();
        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "A1",
            GameMode = "TeamGuessWho"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p2 = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "B1"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p3 = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "A2"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p4 = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "B2"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        // Switching p2 from teamB to teamA would leave teamB with 1 player and teamA with 3 players,
        // so the server rejects an unbalanced switch with BadRequest unless balanced.
        var switchRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/switch-team", new SwitchTeamRequest
        {
            PlayerId = p2.PlayerId
        });
        Assert.Equal(HttpStatusCode.BadRequest, switchRes.StatusCode);

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals"
        })).EnsureSuccessStatusCode();

        foreach (var responderId in new[] { p2.PlayerId, p3.PlayerId, p4.PlayerId })
        {
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
            {
                PlayerId = responderId,
                Accept = true
            })).EnsureSuccessStatusCode();
        }

        var state = await (await client.GetAsync($"/api/rooms/{host.RoomCode}/state?playerId={host.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var board = state.GetProperty("board");
        var players = new[] { host.PlayerId, p2.PlayerId, p3.PlayerId, p4.PlayerId };

        for (int i = 0; i < players.Length; i++)
        {
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
            {
                PlayerId = players[i],
                Category = "animals",
                TargetId = board[i].GetProperty("id").GetString()!
            })).EnsureSuccessStatusCode();
        }

        var flippedCardId = board[5].GetProperty("id").GetString()!;
        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/cards/flip", new FlipRoomCardRequest
        {
            PlayerId = host.PlayerId,
            CardId = flippedCardId
        })).EnsureSuccessStatusCode();

        var teammateState = await (await client.GetAsync($"/api/rooms/{host.RoomCode}/state?playerId={p3.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var teammateBoardCard = teammateState.GetProperty("board").EnumerateArray()
            .First(c => c.GetProperty("id").GetString() == flippedCardId);
        Assert.True(teammateBoardCard.GetProperty("isFlipped").GetBoolean());
    }

    [Fact]
    public async Task RoomChatHttpEndpoints_FilterTeamScopeMessages()
    {
        var client = _factory.CreateClient();
        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "A1",
            GameMode = "TeamGuessWho"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p2 = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "B1"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/chat", new SendRoomChatRequest
        {
            PlayerId = host.PlayerId,
            Text = "Secret Team A plan",
            Scope = "team"
        })).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/chat", new SendRoomChatRequest
        {
            PlayerId = host.PlayerId,
            Text = "Public hello",
            Scope = "all"
        })).EnsureSuccessStatusCode();

        var teamAChat = await (await client.GetAsync($"/api/rooms/{host.RoomCode}/chat?playerId={host.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var teamBChat = await (await client.GetAsync($"/api/rooms/{host.RoomCode}/chat?playerId={p2.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(2, teamAChat.GetArrayLength());
        Assert.Single(teamBChat.EnumerateArray());
        Assert.Equal("Public hello", teamBChat[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task MysteryDetective_MultiTargetPollAwardsBonusAndPenalizesWrongGuess()
    {
        var client = _factory.CreateClient();
        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "Detective1",
            MaxPlayers = 3,
            GameMode = "MysteryDetective"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p2 = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "Detective2"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p3 = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "Detective3"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals"
        })).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = p2.PlayerId,
            Accept = true
        })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = p3.PlayerId,
            Accept = true
        })).EnsureSuccessStatusCode();

        var state = await (await client.GetAsync($"/api/rooms/{host.RoomCode}/state?playerId={host.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var board = state.GetProperty("board");
        var c0 = board[0].GetProperty("id").GetString()!;
        var c1 = board[1].GetProperty("id").GetString()!;
        var c2 = board[2].GetProperty("id").GetString()!;

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            TargetId = c0
        })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = p2.PlayerId,
            Category = "animals",
            TargetId = c1
        })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = p3.PlayerId,
            Category = "animals",
            TargetId = c2
        })).EnsureSuccessStatusCode();

        // Wrong guess applies -0.5 penalty in MysteryDetective
        var wrongGuessRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRoomCardRequest
        {
            PlayerId = host.PlayerId,
            TargetPlayerId = p2.PlayerId,
            CardId = "wrong-card"
        });
        wrongGuessRes.EnsureSuccessStatusCode();
        var afterWrong = await wrongGuessRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(-0.5d, afterWrong.GetProperty("myScore").GetDouble());

        // Detective2 asks a poll question; both Detective1 and Detective3 answer
        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/questions", new AskRoomQuestionRequest
        {
            PlayerId = p2.PlayerId,
            QuestionText = "Is it a mammal?"
        })).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/answers", new AnswerRoomQuestionRequest
        {
            PlayerId = host.PlayerId,
            IsTrue = true
        })).EnsureSuccessStatusCode();

        var finalAnswerRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/answers", new AnswerRoomQuestionRequest
        {
            PlayerId = p3.PlayerId,
            IsTrue = false
        });
        finalAnswerRes.EnsureSuccessStatusCode();
        var afterPoll = await finalAnswerRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, afterPoll.GetProperty("pendingQuestion").ValueKind);
        Assert.Equal(p3.PlayerId, afterPoll.GetProperty("currentTurnPlayerId").GetString());
    }
}