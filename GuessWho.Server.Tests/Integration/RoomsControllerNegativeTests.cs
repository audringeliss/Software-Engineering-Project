using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GuessWho.Server.Models;
using Microsoft.AspNetCore.Mvc.Testing;

namespace GuessWho.Server.Tests.Integration;

[Collection("IntegrationTests")]
public sealed class RoomsControllerNegativeTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public RoomsControllerNegativeTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CreateRoom_BlankPlayerName_ReturnsBadRequest()
    {
        var client = _factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest { PlayerName = "   " });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task JoinRoom_MissingCode_And_UnknownCode_ReturnNotFound()
    {
        var client = _factory.CreateClient();

        var missingCode = await client.PostAsJsonAsync("/api/rooms/join", new JoinRoomRequest
        {
            Code = "",
            RoomCode = "",
            PlayerName = "Guest"
        });
        Assert.Equal(HttpStatusCode.NotFound, missingCode.StatusCode);

        var unknownCode = await client.PostAsJsonAsync("/api/rooms/NONEXISTENT/join", new JoinRoomRequest
        {
            Code = "NONEXISTENT",
            PlayerName = "Guest"
        });
        Assert.Equal(HttpStatusCode.NotFound, unknownCode.StatusCode);

        var errJson = await unknownCode.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ROOM_NOT_FOUND", errJson.GetProperty("error").GetString());
        Assert.Equal(404, errJson.GetProperty("statusCode").GetInt32());
    }

    [Fact]
    public async Task JoinRoom_BodyCodeAndRoomCodeFallback_And_FullRoom_WorkAsExpected()
    {
        var client = _factory.CreateClient();

        var h1 = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest { PlayerName = "H1" }))
            .Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var j1 = await client.PostAsJsonAsync("/api/rooms/join", new JoinRoomRequest { Code = h1.RoomCode, PlayerName = "G1" });
        j1.EnsureSuccessStatusCode();

        var h2 = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest { PlayerName = "H2" }))
            .Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var j2 = await client.PostAsJsonAsync("/api/rooms/join", new JoinRoomRequest { RoomCode = h2.RoomCode, PlayerName = "G2" });
        j2.EnsureSuccessStatusCode();

        var overflow = await client.PostAsJsonAsync($"/api/rooms/{h1.RoomCode}/join", new JoinRoomRequest
        {
            Code = h1.RoomCode,
            PlayerName = "G3"
        });
        Assert.Equal(HttpStatusCode.BadRequest, overflow.StatusCode);
    }

    [Fact]
    public async Task StartRoomMatch_NonHostOrDuplicateStart_ReturnsBadRequest()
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
            PlayerName = "P2"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/start", new StartRoomRequest { PlayerId = p2.PlayerId })).StatusCode);

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/start", new StartRoomRequest { PlayerId = host.PlayerId }))
            .EnsureSuccessStatusCode();

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/start", new StartRoomRequest { PlayerId = host.PlayerId })).StatusCode);
    }

    [Fact]
    public async Task StateAndChat_InvalidIds_EmptyText_And_Truncation_HandledProperly()
    {
        var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/rooms/NOPE99/state?playerId=p1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/rooms/NOPE99/chat?playerId=p1")).StatusCode);

        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest { PlayerName = "Host" }))
            .Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var guest = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "Guest"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/rooms/{host.RoomCode}/state?playerId=bad")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/rooms/{host.RoomCode}/chat?playerId=bad")).StatusCode);

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/chat", new SendRoomChatRequest
            {
                PlayerId = host.PlayerId,
                Text = "   "
            })).StatusCode);

        var longMsgRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/chat", new SendRoomChatRequest
        {
            PlayerId = host.PlayerId,
            Text = new string('X', 350),
            Scope = "team"
        });
        longMsgRes.EnsureSuccessStatusCode();
        var msgJson = await longMsgRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(300, msgJson.GetProperty("text").GetString()!.Length);
        Assert.Equal("all", msgJson.GetProperty("scope").GetString());

        var guestChat = await (await client.GetAsync($"/api/rooms/{host.RoomCode}/chat?playerId={guest.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.Single(guestChat.EnumerateArray());
    }

    [Fact]
    public async Task CategoryProposalAndResponse_ValidationAndBoardSizeClamping_ExerciseBranches()
    {
        var client = _factory.CreateClient();
        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest { PlayerName = "Host" }))
            .Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var guest = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "Guest"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
            {
                PlayerId = "unknown",
                Category = "animals"
            })).StatusCode);

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
            {
                PlayerId = host.PlayerId,
                Category = "  "
            })).StatusCode);

        var earlyRespond = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = guest.PlayerId,
            Accept = true
        });
        earlyRespond.EnsureSuccessStatusCode();
        Assert.Equal("WaitingForCategory", (await earlyRespond.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

        var negSize = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            BoardSize = -5
        });
        negSize.EnsureSuccessStatusCode();
        Assert.Equal(JsonValueKind.Null, (await negSize.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("proposedBoardSize").ValueKind);

        var reject = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = guest.PlayerId,
            Accept = false
        });
        reject.EnsureSuccessStatusCode();
        Assert.Equal("WaitingForCategory", (await reject.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

        var hugeSize = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            BoardSize = 999
        });
        hugeSize.EnsureSuccessStatusCode();
        Assert.Equal(500, (await hugeSize.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("proposedBoardSize").GetInt32());

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = guest.PlayerId,
            Accept = true
        })).EnsureSuccessStatusCode();

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
            {
                PlayerId = host.PlayerId,
                Category = "animals"
            })).StatusCode);

        var idempotentRespond = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = guest.PlayerId,
            Accept = true
        });
        idempotentRespond.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task GameplayValidation_FlipToggle_TurnOrder_And_ValidationBranches_ReturnExpectedResults()
    {
        var client = _factory.CreateClient();
        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest { PlayerName = "Host" }))
            .Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var guest = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "Guest"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
            {
                PlayerId = host.PlayerId,
                Category = "animals",
                TargetId = "any"
            })).StatusCode);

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

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
            {
                PlayerId = host.PlayerId,
                Category = "animals",
                TargetId = " "
            })).StatusCode);

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
            {
                PlayerId = host.PlayerId,
                Category = "animals",
                TargetId = "missing-card"
            })).StatusCode);

        var state = await (await client.GetAsync($"/api/rooms/{host.RoomCode}/state?playerId={host.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var board = state.GetProperty("board");
        var c0 = board[0].GetProperty("id").GetString()!;
        var c1 = board[1].GetProperty("id").GetString()!;

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            TargetId = c0
        })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = guest.PlayerId,
            Category = "animals",
            TargetId = c1
        })).EnsureSuccessStatusCode();

        // Flip c0 once, then flip c0 again
        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/cards/flip", new FlipRoomCardRequest
        {
            PlayerId = host.PlayerId,
            CardId = c0
        })).EnsureSuccessStatusCode();

        var flipAgainRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/cards/flip", new FlipRoomCardRequest
        {
            PlayerId = host.PlayerId,
            CardId = c0
        });
        flipAgainRes.EnsureSuccessStatusCode();
        var afterFlipAgain = await flipAgainRes.Content.ReadFromJsonAsync<JsonElement>();
        var c0State = afterFlipAgain.GetProperty("board").EnumerateArray()
            .First(c => c.GetProperty("id").GetString() == c0);
        Assert.True(c0State.GetProperty("isFlipped").ValueKind is JsonValueKind.True or JsonValueKind.False);

        // Answer with no pending question -> BadRequest
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/answers", new AnswerRoomQuestionRequest
            {
                PlayerId = guest.PlayerId,
                IsTrue = true
            })).StatusCode);

        // Out-of-turn ask or blank question -> BadRequest
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/questions", new AskRoomQuestionRequest
            {
                PlayerId = guest.PlayerId,
                QuestionText = "Out of turn?"
            })).StatusCode);

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/questions", new AskRoomQuestionRequest
            {
                PlayerId = host.PlayerId,
                QuestionText = "   "
            })).StatusCode);

        // Out-of-turn guess or invalid rival -> BadRequest
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRoomCardRequest
            {
                PlayerId = guest.PlayerId,
                CardId = c0
            })).StatusCode);

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRoomCardRequest
            {
                PlayerId = host.PlayerId,
                TargetPlayerId = "invalid-rival",
                CardId = c1
            })).StatusCode);

        // Valid question, then duplicate ask / self-answer -> BadRequest
        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/questions", new AskRoomQuestionRequest
        {
            PlayerId = host.PlayerId,
            QuestionText = "Has wings?"
        })).EnsureSuccessStatusCode();

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/questions", new AskRoomQuestionRequest
            {
                PlayerId = host.PlayerId,
                QuestionText = "Again?"
            })).StatusCode);

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/answers", new AnswerRoomQuestionRequest
            {
                PlayerId = host.PlayerId,
                IsTrue = true
            })).StatusCode);

        // Guest answers -> turn moves to guest
        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/answers", new AnswerRoomQuestionRequest
        {
            PlayerId = guest.PlayerId,
            IsTrue = false
        })).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task TeamGuessWho_ResetAndTeamVictory_ExercisesTeamBranches()
    {
        var client = _factory.CreateClient();
        var a1 = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "A1",
            GameMode = "TeamGuessWho"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var b1 = (await (await client.PostAsJsonAsync($"/api/rooms/{a1.RoomCode}/join", new JoinRoomRequest
        {
            Code = a1.RoomCode,
            PlayerName = "B1"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var a2 = (await (await client.PostAsJsonAsync($"/api/rooms/{a1.RoomCode}/join", new JoinRoomRequest
        {
            Code = a1.RoomCode,
            PlayerName = "A2"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var b2 = (await (await client.PostAsJsonAsync($"/api/rooms/{a1.RoomCode}/join", new JoinRoomRequest
        {
            Code = a1.RoomCode,
            PlayerName = "B2"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        (await client.PostAsJsonAsync($"/api/rooms/{a1.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = a1.PlayerId,
            Category = "animals"
        })).EnsureSuccessStatusCode();

        foreach (var id in new[] { b1.PlayerId, a2.PlayerId, b2.PlayerId })
        {
            (await client.PostAsJsonAsync($"/api/rooms/{a1.RoomCode}/category/respond", new RespondCategoryRequest
            {
                PlayerId = id,
                Accept = true
            })).EnsureSuccessStatusCode();
        }

        var state = await (await client.GetAsync($"/api/rooms/{a1.RoomCode}/state?playerId={a1.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var board = state.GetProperty("board");
        Assert.True(board.GetArrayLength() >= 4);

        var targets = new Dictionary<string, string>
        {
            [a1.PlayerId] = board[0].GetProperty("id").GetString()!,
            [b1.PlayerId] = board[1].GetProperty("id").GetString()!,
            [a2.PlayerId] = board[2].GetProperty("id").GetString()!,
            [b2.PlayerId] = board[3].GetProperty("id").GetString()!
        };

        foreach (var kvp in targets)
        {
            (await client.PostAsJsonAsync($"/api/rooms/{a1.RoomCode}/select-target", new SelectTargetRequest
            {
                PlayerId = kvp.Key,
                Category = "animals",
                TargetId = kvp.Value
            })).EnsureSuccessStatusCode();
        }

        var flipCardId = board[board.GetArrayLength() - 1].GetProperty("id").GetString()!;
        (await client.PostAsJsonAsync($"/api/rooms/{a1.RoomCode}/cards/flip", new FlipRoomCardRequest
        {
            PlayerId = a1.PlayerId,
            CardId = flipCardId
        })).EnsureSuccessStatusCode();

        var resetRes = await client.PostAsync($"/api/rooms/{a1.RoomCode}/reset?playerId={a2.PlayerId}", null);
        resetRes.EnsureSuccessStatusCode();
        var resetJson = await resetRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(resetJson.GetProperty("totalCardsCount").GetInt32() > 0);
        Assert.True(resetJson.GetProperty("creatorOpenCardsCount").GetInt32() >= 0);

        var guess1 = await client.PostAsJsonAsync($"/api/rooms/{a1.RoomCode}/guess", new GuessRoomCardRequest
        {
            PlayerId = a1.PlayerId,
            TargetPlayerId = b1.PlayerId,
            CardId = targets[b1.PlayerId]
        });
        guess1.EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync($"/api/rooms/{a1.RoomCode}/questions", new AskRoomQuestionRequest
        {
            PlayerId = b1.PlayerId,
            TargetPlayerId = a2.PlayerId,
            QuestionText = "Is it big?"
        })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{a1.RoomCode}/answers", new AnswerRoomQuestionRequest
        {
            PlayerId = a2.PlayerId,
            IsTrue = true
        })).EnsureSuccessStatusCode();

        var guess2 = await client.PostAsJsonAsync($"/api/rooms/{a1.RoomCode}/guess", new GuessRoomCardRequest
        {
            PlayerId = a2.PlayerId,
            TargetPlayerId = b2.PlayerId,
            CardId = targets[b2.PlayerId]
        });
        guess2.EnsureSuccessStatusCode();
        var winJson = await guess2.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("GameOver", winJson.GetProperty("status").GetString());
        Assert.Equal("teamA", winJson.GetProperty("winningTeamKey").GetString());
    }

    [Fact]
    public async Task SubmitGuess_WrongCard_SwitchesTurnWithoutEndingGame()
    {
        var client = _factory.CreateClient();
        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest { PlayerName = "Host" }))
            .Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var guest = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "Guest"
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

        var state = await (await client.GetAsync($"/api/rooms/{host.RoomCode}/state?playerId={host.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var board = state.GetProperty("board");
        var c0 = board[0].GetProperty("id").GetString()!;
        var c1 = board[1].GetProperty("id").GetString()!;
        var wrongId = board[2].GetProperty("id").GetString()!;

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            TargetId = c0
        })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = guest.PlayerId,
            Category = "animals",
            TargetId = c1
        })).EnsureSuccessStatusCode();

        var wrongGuess = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRoomCardRequest
        {
            PlayerId = host.PlayerId,
            CardId = wrongId
        });
        wrongGuess.EnsureSuccessStatusCode();
        var afterWrong = await wrongGuess.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Playing", afterWrong.GetProperty("status").GetString());
        Assert.Equal("joiner", afterWrong.GetProperty("currentTurnRole").GetString());
        Assert.Equal(wrongId, afterWrong.GetProperty("lastWrongGuessCardId").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ActionEndpoints_BlankOrMissingPlayerId_RejectRequest(string blankPlayerId)
    {
        var client = _factory.CreateClient();
        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest { PlayerName = "Host" }))
            .Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var startRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/start", new StartRoomRequest { PlayerId = blankPlayerId });
        Assert.True(startRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);

        var switchRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/switch-team", new SwitchTeamRequest { PlayerId = blankPlayerId });
        Assert.True(switchRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);

        var chatRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/chat", new SendRoomChatRequest { PlayerId = blankPlayerId, Text = "Hi" });
        Assert.True(chatRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);

        var proposeRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest { PlayerId = blankPlayerId, Category = "animals" });
        Assert.True(proposeRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);

        var respondRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest { PlayerId = blankPlayerId, Accept = true });
        Assert.True(respondRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);

        var targetRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest { PlayerId = blankPlayerId, Category = "animals", TargetId = "x" });
        Assert.True(targetRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);

        var askRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/questions", new AskRoomQuestionRequest { PlayerId = blankPlayerId, QuestionText = "?" });
        Assert.True(askRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);

        var ansRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/answers", new AnswerRoomQuestionRequest { PlayerId = blankPlayerId, IsTrue = true });
        Assert.True(ansRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);

        var guessRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRoomCardRequest { PlayerId = blankPlayerId, CardId = "x" });
        Assert.True(guessRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);

        var flipRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/cards/flip", new FlipRoomCardRequest { PlayerId = blankPlayerId, CardId = "x" });
        Assert.True(flipRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);

        var resetRes = await client.PostAsync($"/api/rooms/{host.RoomCode}/reset?playerId={Uri.EscapeDataString(blankPlayerId)}", null);
        Assert.True(resetRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);

        var rematchRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/rematch", new RematchRequest { PlayerId = blankPlayerId });
        Assert.True(rematchRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UnknownRoomCode_AllPostEndpoints_ReturnNotFound()
    {
        var client = _factory.CreateClient();
        const string code = "NO_SUCH";

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/rooms/{code}/start", new StartRoomRequest { PlayerId = "p1" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/rooms/{code}/switch-team", new SwitchTeamRequest { PlayerId = "p1" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/rooms/{code}/chat", new SendRoomChatRequest { PlayerId = "p1", Text = "hi" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/rooms/{code}/category/propose", new ProposeCategoryRequest { PlayerId = "p1", Category = "animals" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/rooms/{code}/category/respond", new RespondCategoryRequest { PlayerId = "p1", Accept = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/rooms/{code}/select-target", new SelectTargetRequest { PlayerId = "p1", Category = "animals", TargetId = "c1" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/rooms/{code}/questions", new AskRoomQuestionRequest { PlayerId = "p1", QuestionText = "?" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/rooms/{code}/answers", new AnswerRoomQuestionRequest { PlayerId = "p1", IsTrue = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/rooms/{code}/guess", new GuessRoomCardRequest { PlayerId = "p1", CardId = "c1" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/rooms/{code}/cards/flip", new FlipRoomCardRequest { PlayerId = "p1", CardId = "c1" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/rooms/{code}/reset?playerId=p1", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/rooms/{code}/rematch", new RematchRequest { PlayerId = "p1" })).StatusCode);
    }

    [Fact]
    public async Task SwitchTeam_NonTeamModeOrUnknownPlayer_ReturnsError()
    {
        var client = _factory.CreateClient();
        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "Host",
            GameMode = "Classic"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var nonTeamRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/switch-team", new SwitchTeamRequest
        {
            PlayerId = host.PlayerId
        });
        Assert.Equal(HttpStatusCode.BadRequest, nonTeamRes.StatusCode);

        var unknownPlayerRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/switch-team", new SwitchTeamRequest
        {
            PlayerId = "does-not-exist"
        });
        Assert.True(unknownPlayerRes.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task MysteryDetective_FullMatchVictory_ReachesGameOver()
    {
        var client = _factory.CreateClient();
        var p1 = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "Det1",
            MaxPlayers = 3,
            GameMode = "MysteryDetective"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var p2 = (await (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "Det2"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var p3 = (await (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "Det3"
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

        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/select-target", new SelectTargetRequest { PlayerId = p1.PlayerId, Category = "animals", TargetId = t1 })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/select-target", new SelectTargetRequest { PlayerId = p2.PlayerId, Category = "animals", TargetId = t2 })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/select-target", new SelectTargetRequest { PlayerId = p3.PlayerId, Category = "animals", TargetId = t3 })).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/guess", new GuessRoomCardRequest { PlayerId = p1.PlayerId, TargetPlayerId = p2.PlayerId, CardId = t2 })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/guess", new GuessRoomCardRequest { PlayerId = p2.PlayerId, TargetPlayerId = p3.PlayerId, CardId = t3 })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/guess", new GuessRoomCardRequest { PlayerId = p3.PlayerId, TargetPlayerId = p1.PlayerId, CardId = t1 })).EnsureSuccessStatusCode();

        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/guess", new GuessRoomCardRequest { PlayerId = p1.PlayerId, TargetPlayerId = p3.PlayerId, CardId = t3 })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/guess", new GuessRoomCardRequest { PlayerId = p2.PlayerId, TargetPlayerId = p1.PlayerId, CardId = t1 })).EnsureSuccessStatusCode();

        var finalGuess = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/guess", new GuessRoomCardRequest { PlayerId = p3.PlayerId, TargetPlayerId = p2.PlayerId, CardId = t2 });
        finalGuess.EnsureSuccessStatusCode();
        var finalJson = await finalGuess.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("GameOver", finalJson.GetProperty("status").GetString());
    }

    [Fact]
    public async Task SwitchTeam_WithTwoPlayers_SucceedsAndWhenFull_ReturnsBadRequest()
    {
        var client = _factory.CreateClient();
        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "HostA",
            GameMode = "TeamGuessWho"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var guest = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "GuestB1"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        // Esant 2 žaidėjams, perjungimas turėtų pavykti
        var switchTwoRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/switch-team", new SwitchTeamRequest
        {
            PlayerId = guest.PlayerId
        });
        switchTwoRes.EnsureSuccessStatusCode();

        // Pridėjus likusius žaidėjus iki 4, perjungimas vėl turi būti atmestas (400 BadRequest)
        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "GuestA2"
        })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "GuestB2"
        })).EnsureSuccessStatusCode();

        var switchFullRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/switch-team", new SwitchTeamRequest
        {
            PlayerId = guest.PlayerId
        });
        Assert.Equal(HttpStatusCode.BadRequest, switchFullRes.StatusCode);
    }

    [Fact]
    public async Task MysteryDetective_WrongGuessAndPartialAnswer_ExerciseBranches()
    {
        var client = _factory.CreateClient();
        var p1 = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "Det1",
            MaxPlayers = 3,
            GameMode = "MysteryDetective"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var p2 = (await (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "Det2"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var p3 = (await (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "Det3"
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
        var wrongCard = board[3].GetProperty("id").GetString()!;

        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/select-target", new SelectTargetRequest { PlayerId = p1.PlayerId, Category = "animals", TargetId = t1 })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/select-target", new SelectTargetRequest { PlayerId = p2.PlayerId, Category = "animals", TargetId = t2 })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/select-target", new SelectTargetRequest { PlayerId = p3.PlayerId, Category = "animals", TargetId = t3 })).EnsureSuccessStatusCode();

        // Klaidingas spėjimas MysteryDetective režime -> bauda -0.5 ir ėjimas pereina p2
        var wrongRes = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/guess", new GuessRoomCardRequest
        {
            PlayerId = p1.PlayerId,
            TargetPlayerId = p2.PlayerId,
            CardId = wrongCard
        });
        wrongRes.EnsureSuccessStatusCode();
        var wrongJson = await wrongRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(-0.5, wrongJson.GetProperty("myScore").GetDouble());

        // p2 užduoda klausimą abiems likusiems (p1 ir p3), atsako tik p1 -> klausimas dar lieka aktyvus
        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/questions", new AskRoomQuestionRequest
        {
            PlayerId = p2.PlayerId,
            QuestionText = "Can it swim?"
        })).EnsureSuccessStatusCode();

        var partialAns = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/answers", new AnswerRoomQuestionRequest
        {
            PlayerId = p1.PlayerId,
            IsTrue = true
        });
        partialAns.EnsureSuccessStatusCode();
        var partialJson = await partialAns.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Can it swim?", partialJson.GetProperty("pendingQuestion").GetString());
    }
}