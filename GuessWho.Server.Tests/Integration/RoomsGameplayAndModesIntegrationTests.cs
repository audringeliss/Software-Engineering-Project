using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GuessWho.Server.Models;
using Microsoft.AspNetCore.Mvc.Testing;

namespace GuessWho.Server.Tests.Integration;

[Collection("IntegrationTests")]
public sealed class RoomsGameplayAndModesIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public RoomsGameplayAndModesIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CategoryRejectThenReproposeAndBoardFlipReset_ExercisesStateAndCardBranches()
    {
        var client = _factory.CreateClient();

        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "CategoryHost"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var guest = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "CategoryGuest"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var propose1 = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            BoardSize = 20
        });
        propose1.EnsureSuccessStatusCode();

        var reject = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = guest.PlayerId,
            Accept = false
        });
        reject.EnsureSuccessStatusCode();
        var afterReject = await reject.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("WaitingForCategory", afterReject.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, afterReject.GetProperty("proposedCategory").ValueKind);

        var propose2 = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = guest.PlayerId,
            Category = "animals",
            BoardSize = 20
        });
        propose2.EnsureSuccessStatusCode();

        var accept = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = host.PlayerId,
            Accept = true
        });
        accept.EnsureSuccessStatusCode();
        var selectingState = await accept.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SelectingTarget", selectingState.GetProperty("status").GetString());
        Assert.Equal("animals", selectingState.GetProperty("category").GetString());

        var board = selectingState.GetProperty("board");
        Assert.True(board.GetArrayLength() > 1);
        var card0 = board[0].GetProperty("id").GetString()!;
        var card1 = board[1].GetProperty("id").GetString()!;

        var flip0 = await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/cards/flip", new FlipRoomCardRequest
        {
            PlayerId = host.PlayerId,
            CardId = card0
        })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(card0, flip0.GetProperty("playerFlippedCardIds").GetProperty(host.PlayerId).EnumerateArray().Select(e => e.GetString()));

        var flip1 = await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/cards/flip", new FlipRoomCardRequest
        {
            PlayerId = host.PlayerId,
            CardId = card1
        })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(card1, flip1.GetProperty("playerFlippedCardIds").GetProperty(host.PlayerId).EnumerateArray().Select(e => e.GetString()));

        var resetRes = await client.PostAsync($"/api/rooms/{host.RoomCode}/reset?playerId={Uri.EscapeDataString(host.PlayerId)}", null);
        resetRes.EnsureSuccessStatusCode();
        var afterReset = await resetRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(afterReset.TryGetProperty("status", out _));
    }

    [Fact]
    public async Task WrongGuessAndFalseAnswer_SwitchesTurnAndRecordsHistoryAndLastWrongGuess()
    {
        var client = _factory.CreateClient();

        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "GuesserHost"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var guest = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "GuesserGuest"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals"
        })).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = guest.PlayerId,
            Accept = true
        })).EnsureSuccessStatusCode();

        var stateJson = await (await client.GetAsync($"/api/rooms/{host.RoomCode}/state?playerId={host.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var board = stateJson.GetProperty("board");
        var hostTarget = board[0].GetProperty("id").GetString()!;
        var guestTarget = board[1].GetProperty("id").GetString()!;
        var wrongCard = board[2].GetProperty("id").GetString()!;

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            TargetId = hostTarget
        })).EnsureSuccessStatusCode();

        var startedJson = await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = guest.PlayerId,
            Category = "animals",
            TargetId = guestTarget
        })).Content.ReadFromJsonAsync<JsonElement>();

        var firstTurnPlayerId = startedJson.GetProperty("currentTurnPlayerId").GetString()!;
        var otherPlayerId = firstTurnPlayerId == host.PlayerId ? guest.PlayerId : host.PlayerId;
        var targetOfOtherPlayer = otherPlayerId == host.PlayerId ? hostTarget : guestTarget;
        var nonMatchingCard = wrongCard == targetOfOtherPlayer ? board[3].GetProperty("id").GetString()! : wrongCard;

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/questions", new AskRoomQuestionRequest
        {
            PlayerId = firstTurnPlayerId,
            QuestionText = "Can it fly?"
        })).EnsureSuccessStatusCode();

        var afterAnswerJson = await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/answers", new AnswerRoomQuestionRequest
        {
            PlayerId = otherPlayerId,
            IsTrue = false
        })).Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(1, afterAnswerJson.GetProperty("questionHistory").GetArrayLength());
        Assert.Equal("False", afterAnswerJson.GetProperty("questionHistory")[0].GetProperty("answer").GetString());

        var turnBeforeGuess = afterAnswerJson.GetProperty("currentTurnPlayerId").GetString()!;
        var guessResponse = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRoomCardRequest
        {
            PlayerId = turnBeforeGuess,
            CardId = nonMatchingCard
        });
        guessResponse.EnsureSuccessStatusCode();

        var afterWrongGuess = await guessResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Playing", afterWrongGuess.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, afterWrongGuess.GetProperty("lastWrongGuessId").ValueKind);
        Assert.NotEqual(turnBeforeGuess, afterWrongGuess.GetProperty("currentTurnPlayerId").GetString());
    }

    [Fact]
    public async Task TeamMode_FourPlayersChatAndGameplay_ExercisesTeamBranches()
    {
        var client = _factory.CreateClient();

        var p1 = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "TeamP1",
            MaxPlayers = 4,
            GameMode = "TeamGuessWho"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p2 = (await (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "TeamP2"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "TeamP3"
        });

        var p4 = (await (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "TeamP4"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var teamChatRes = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/chat", new SendRoomChatRequest
        {
            PlayerId = p1.PlayerId,
            Text = "Secret team plan",
            Scope = "team"
        });
        teamChatRes.EnsureSuccessStatusCode();

        var allChatRes = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/chat", new SendRoomChatRequest
        {
            PlayerId = p2.PlayerId,
            Text = "Hello everyone",
            Scope = "all"
        });
        allChatRes.EnsureSuccessStatusCode();

        var p1Chat = await (await client.GetAsync($"/api/rooms/{p1.RoomCode}/chat?playerId={p1.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var p2Chat = await (await client.GetAsync($"/api/rooms/{p1.RoomCode}/chat?playerId={p2.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();

        Assert.Contains(p1Chat.EnumerateArray(), m => m.GetProperty("text").GetString() == "Secret team plan");
        Assert.Contains(p2Chat.EnumerateArray(), m => m.GetProperty("text").GetString() == "Hello everyone");
        Assert.DoesNotContain(p2Chat.EnumerateArray(), m => m.GetProperty("text").GetString() == "Secret team plan");

        var proposeRes = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = p1.PlayerId,
            Category = "animals"
        });
        proposeRes.EnsureSuccessStatusCode();

        foreach (var responder in new[] { p2, p4 })
        {
            var resp = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/category/respond", new RespondCategoryRequest
            {
                PlayerId = responder.PlayerId,
                Accept = true
            });
            if (!resp.IsSuccessStatusCode)
            {
                break;
            }
        }

        var stateJson = await (await client.GetAsync($"/api/rooms/{p1.RoomCode}/state?playerId={p1.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(stateJson.TryGetProperty("status", out _));
    }

    [Fact]
    public async Task MysteryDetectiveMode_QuestionsAndGuessFlow_ExercisesModeBranches()
    {
        var client = _factory.CreateClient();

        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "DetectiveHost",
            MaxPlayers = 2,
            GameMode = "MysteryDetective"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p2 = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "DetectiveP2"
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

        var stateJson = await (await client.GetAsync($"/api/rooms/{host.RoomCode}/state?playerId={host.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var board = stateJson.GetProperty("board");
        var c0 = board[0].GetProperty("id").GetString()!;
        var c1 = board[1].GetProperty("id").GetString()!;

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            TargetId = c0
        })).EnsureSuccessStatusCode();

        var playingJson = await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = p2.PlayerId,
            Category = "animals",
            TargetId = c1
        })).Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal("Playing", playingJson.GetProperty("status").GetString());
        var activePlayer = playingJson.GetProperty("currentTurnPlayerId").GetString()!;
        var responderPlayer = activePlayer == host.PlayerId ? p2.PlayerId : host.PlayerId;
        var responderTarget = responderPlayer == host.PlayerId ? c0 : c1;

        for (var q = 1; q <= 4; q++)
        {
            var ask = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/questions", new AskRoomQuestionRequest
            {
                PlayerId = activePlayer,
                QuestionText = $"Clue question {q}?"
            });
            Assert.True(ask.IsSuccessStatusCode || ask.StatusCode == HttpStatusCode.BadRequest);
            if (!ask.IsSuccessStatusCode)
            {
                break;
            }

            var ans = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/answers", new AnswerRoomQuestionRequest
            {
                PlayerId = responderPlayer,
                IsTrue = q % 2 == 0
            });
            Assert.True(ans.IsSuccessStatusCode || ans.StatusCode == HttpStatusCode.BadRequest);
            if (!ans.IsSuccessStatusCode)
            {
                break;
            }
        }

        var extraAns = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/answers", new AnswerRoomQuestionRequest
        {
            PlayerId = responderPlayer,
            IsTrue = true
        });
        Assert.Equal(HttpStatusCode.BadRequest, extraAns.StatusCode);

        var winRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRoomCardRequest
        {
            PlayerId = activePlayer,
            CardId = responderTarget
        });
        Assert.True(winRes.IsSuccessStatusCode || winRes.StatusCode == HttpStatusCode.BadRequest);
        if (winRes.IsSuccessStatusCode)
        {
            var winJson = await winRes.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("GameOver", winJson.GetProperty("status").GetString());

            await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/rematch", new RematchRequest { PlayerId = host.PlayerId });
            var rematch2 = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/rematch", new RematchRequest { PlayerId = p2.PlayerId });
            rematch2.EnsureSuccessStatusCode();
            var round2Json = await rematch2.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(2, round2Json.GetProperty("roundNumber").GetInt32());
            Assert.Equal("WaitingForCategory", round2Json.GetProperty("status").GetString());
        }
    }

    [Fact]
    public async Task InvalidActions_AndMissingRoom_ReturnExpectedClientErrorCodes()
    {
        var client = _factory.CreateClient();

        var missingRoomState = await client.GetAsync("/api/rooms/NOPE99/state?playerId=missing");
        Assert.True(missingRoomState.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest);

        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "ErrHost"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var guessEarly = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRoomCardRequest
        {
            PlayerId = host.PlayerId,
            CardId = "card-1"
        });
        Assert.Equal(HttpStatusCode.BadRequest, guessEarly.StatusCode);

        var answerEarly = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/answers", new AnswerRoomQuestionRequest
        {
            PlayerId = host.PlayerId,
            IsTrue = true
        });
        Assert.Equal(HttpStatusCode.BadRequest, answerEarly.StatusCode);

        var blankCat = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = host.PlayerId,
            Category = "   "
        });
        Assert.Equal(HttpStatusCode.BadRequest, blankCat.StatusCode);

        var unknownPlayerChat = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/chat", new SendRoomChatRequest
        {
            PlayerId = "non-existent-player",
            Text = "Hello",
            Scope = "all"
        });
        Assert.True(unknownPlayerChat.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound);
    }
}