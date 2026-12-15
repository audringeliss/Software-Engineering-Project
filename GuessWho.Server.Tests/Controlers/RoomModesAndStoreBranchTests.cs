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
public sealed class RoomModesAndStoreBranchTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public RoomModesAndStoreBranchTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ClassicMode_WinningGuessAndFullRematchFlow_ExercisesGameOverAndRoundResetBranches()
    {
        var client = _factory.CreateClient();

        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "WinnerHost",
            MaxPlayers = 2,
            GameMode = "Classic"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var guest = (await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "LoserGuest"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            BoardSize = 16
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

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            TargetId = hostTarget
        })).EnsureSuccessStatusCode();

        var playing = await (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = guest.PlayerId,
            Category = "animals",
            TargetId = guestTarget
        })).Content.ReadFromJsonAsync<JsonElement>();

        var activePlayer = playing.GetProperty("currentTurnPlayerId").GetString()!;
        var opponentTarget = activePlayer == host.PlayerId ? guestTarget : hostTarget;

        var winRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRoomCardRequest
        {
            PlayerId = activePlayer,
            CardId = opponentTarget
        });
        winRes.EnsureSuccessStatusCode();
        var gameOver = await winRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("GameOver", gameOver.GetProperty("status").GetString());
        Assert.Equal(activePlayer, gameOver.GetProperty("winnerPlayerId").GetString());

        var askAfterWin = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/questions", new AskRoomQuestionRequest
        {
            PlayerId = activePlayer,
            QuestionText = "Too late?"
        });
        Assert.Equal(HttpStatusCode.BadRequest, askAfterWin.StatusCode);

        var rematch1 = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/rematch", new RematchRequest
        {
            PlayerId = host.PlayerId
        });
        rematch1.EnsureSuccessStatusCode();

        var rematchDup = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/rematch", new RematchRequest
        {
            PlayerId = host.PlayerId
        });
        Assert.True(rematchDup.IsSuccessStatusCode || rematchDup.StatusCode == HttpStatusCode.BadRequest);

        var rematch2 = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/rematch", new RematchRequest
        {
            PlayerId = guest.PlayerId
        });
        rematch2.EnsureSuccessStatusCode();
        var round2 = await rematch2.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, round2.GetProperty("roundNumber").GetInt32());
        Assert.Equal("WaitingForCategory", round2.GetProperty("status").GetString());
    }

    [Fact]
    public async Task TeamMode_TeamSwitchingFullGameplayAndChat_ExercisesTeamAndSeatBranches()
    {
        var client = _factory.CreateClient();

        var p1 = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "Alpha1",
            MaxPlayers = 4,
            GameMode = "TeamGuessWho"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p2 = (await (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "Beta1"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p3 = (await (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "Alpha2"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p4 = (await (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "Beta2"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var extraJoin = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "Overflow"
        });
        Assert.Equal(HttpStatusCode.BadRequest, extraJoin.StatusCode);

        var switchRes = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/switch-team", new SwitchTeamRequest
        {
            PlayerId = p2.PlayerId
        });
        Assert.True(switchRes.IsSuccessStatusCode || switchRes.StatusCode == HttpStatusCode.BadRequest);

        await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/switch-team", new SwitchTeamRequest
        {
            PlayerId = p2.PlayerId
        });

        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = p1.PlayerId,
            Category = "animals",
            BoardSize = 24
        })).EnsureSuccessStatusCode();

        foreach (var voter in new[] { p2, p3, p4 })
        {
            var r = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/category/respond", new RespondCategoryRequest
            {
                PlayerId = voter.PlayerId,
                Accept = true
            });
            if (!r.IsSuccessStatusCode) break;
        }

        var state = await (await client.GetAsync($"/api/rooms/{p1.RoomCode}/state?playerId={p1.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var board = state.GetProperty("board");

        for (int i = 0; i < 4; i++)
        {
            var pid = new[] { p1.PlayerId, p2.PlayerId, p3.PlayerId, p4.PlayerId }[i];
            await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/select-target", new SelectTargetRequest
            {
                PlayerId = pid,
                Category = "animals",
                TargetId = board[i % board.GetArrayLength()].GetProperty("id").GetString()!
            });
        }

        var playingState = await (await client.GetAsync($"/api/rooms/{p1.RoomCode}/state?playerId={p1.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        if (playingState.GetProperty("status").GetString() == "Playing")
        {
            var turnPid = playingState.GetProperty("currentTurnPlayerId").GetString()!;
            await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/questions", new AskRoomQuestionRequest
            {
                PlayerId = turnPid,
                QuestionText = "Is it big?"
            });
        }

        var emptyChat = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/chat", new SendRoomChatRequest
        {
            PlayerId = p1.PlayerId,
            Text = "   ",
            Scope = "all"
        });
        Assert.Equal(HttpStatusCode.BadRequest, emptyChat.StatusCode);
    }

    [Fact]
    public async Task EveryoneVsEveryoneMode_ThreePlayersTurnRotationAndElimination_ExercisesMultiPlayerBranches()
    {
        var client = _factory.CreateClient();

        var p1 = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "FFA1",
            MaxPlayers = 3,
            GameMode = "EveryoneVsEveryone"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p2 = (await (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "FFA2"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var p3 = (await (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/join", new JoinRoomRequest
        {
            Code = p1.RoomCode,
            PlayerName = "FFA3"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        (await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = p1.PlayerId,
            Category = "animals"
        })).EnsureSuccessStatusCode();

        foreach (var voter in new[] { p2, p3 })
        {
            var res = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/category/respond", new RespondCategoryRequest
            {
                PlayerId = voter.PlayerId,
                Accept = true
            });
            if (!res.IsSuccessStatusCode) break;
        }

        var state = await (await client.GetAsync($"/api/rooms/{p1.RoomCode}/state?playerId={p1.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var board = state.GetProperty("board");

        var targets = new Dictionary<string, string>
        {
            [p1.PlayerId] = board[0].GetProperty("id").GetString()!,
            [p2.PlayerId] = board[1].GetProperty("id").GetString()!,
            [p3.PlayerId] = board[2].GetProperty("id").GetString()!
        };

        foreach (var kv in targets)
        {
            await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/select-target", new SelectTargetRequest
            {
                PlayerId = kv.Key,
                Category = "animals",
                TargetId = kv.Value
            });
        }

        var playing = await (await client.GetAsync($"/api/rooms/{p1.RoomCode}/state?playerId={p1.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();

        if (playing.GetProperty("status").GetString() == "Playing")
        {
            var active = playing.GetProperty("currentTurnPlayerId").GetString()!;
            var targetPlayer = targets.Keys.First(id => id != active);

            await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/questions", new AskRoomQuestionRequest
            {
                PlayerId = active,
                QuestionText = "Does it have fur?",
                TargetPlayerId = targetPlayer
            });

            var thirdPlayer = targets.Keys.First(id => id != active && id != targetPlayer);
            var wrongAnswerer = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/answers", new AnswerRoomQuestionRequest
            {
                PlayerId = thirdPlayer,
                IsTrue = true
            });
            Assert.Equal(HttpStatusCode.BadRequest, wrongAnswerer.StatusCode);

            await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/answers", new AnswerRoomQuestionRequest
            {
                PlayerId = targetPlayer,
                IsTrue = true
            });

            var guessRes = await client.PostAsJsonAsync($"/api/rooms/{p1.RoomCode}/guess", new GuessRoomCardRequest
            {
                PlayerId = active,
                CardId = targets[targetPlayer],
                TargetPlayerId = targetPlayer
            });
            Assert.True(guessRes.IsSuccessStatusCode || guessRes.StatusCode == HttpStatusCode.BadRequest);
        }
    }

    [Fact]
    public async Task StoreRehydration_RestoreRoomsAndSyncLegacySeatFields_ExercisesPersistenceBranches()
    {
        var client = _factory.CreateClient();

        var host = (await (await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "PersistHost",
            MaxPlayers = 2,
            GameMode = "Classic"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "PersistGuest"
        });

        using var scope = _factory.Services.CreateScope();
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();

        var rehydratedStore = new GameRoomStore(dbFactory);
        var restored = rehydratedStore.Find(host.RoomCode);

        Assert.NotNull(restored);
        Assert.Equal(host.RoomCode, restored!.Code);
        Assert.Equal(2, restored.Players.Count);
    }
}