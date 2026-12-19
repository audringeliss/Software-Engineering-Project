using System.Net.Http.Json;
using System.Text.Json;
using GuessWho.Server.Models;
using GuessWho.Server.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace GuessWho.Server.Tests.Integration;

[Collection("IntegrationTests")]
public sealed class TimedTurnIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public TimedTurnIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ExpiredAskAndAnswerPhasesAdvanceAndBroadcastUpdatedTurnState()
    {
        var client = _factory.CreateClient();
        var createResponse = await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest { PlayerName = "TimerHost" });
        createResponse.EnsureSuccessStatusCode();
        var creator = (await createResponse.Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var joinResponse = await client.PostAsJsonAsync($"/api/rooms/{creator.RoomCode}/join", new JoinRoomRequest
        {
            Code = creator.RoomCode,
            PlayerName = "TimerGuest"
        });
        joinResponse.EnsureSuccessStatusCode();
        var joiner = (await joinResponse.Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var proposeResponse = await client.PostAsJsonAsync($"/api/rooms/{creator.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = creator.PlayerId,
            Category = "animals"
        });
        proposeResponse.EnsureSuccessStatusCode();
        var acceptResponse = await client.PostAsJsonAsync($"/api/rooms/{creator.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = joiner.PlayerId,
            Accept = true
        });
        acceptResponse.EnsureSuccessStatusCode();

        var boardResponse = await client.GetAsync($"/api/rooms/{creator.RoomCode}/state?playerId={creator.PlayerId}");
        boardResponse.EnsureSuccessStatusCode();
        var boardState = await boardResponse.Content.ReadFromJsonAsync<JsonElement>();
        var creatorTarget = boardState.GetProperty("board")[0].GetProperty("id").GetString()!;
        var joinerTarget = boardState.GetProperty("board")[1].GetProperty("id").GetString()!;

        var creatorTargetResponse = await client.PostAsJsonAsync($"/api/rooms/{creator.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = creator.PlayerId,
            Category = "animals",
            TargetId = creatorTarget
        });
        creatorTargetResponse.EnsureSuccessStatusCode();
        var joinerTargetResponse = await client.PostAsJsonAsync($"/api/rooms/{creator.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = joiner.PlayerId,
            Category = "animals",
            TargetId = joinerTarget
        });
        joinerTargetResponse.EnsureSuccessStatusCode();
        var startedState = await joinerTargetResponse.Content.ReadFromJsonAsync<JsonElement>();
        var initialDeadline = DateTimeOffset.Parse(startedState.GetProperty("turnDeadlineAt").GetString()!);
        Assert.InRange((initialDeadline - DateTimeOffset.UtcNow).TotalSeconds, 50, GameRoom.TurnDurationSeconds);

        var hubUrl = new Uri(_factory.Server.BaseAddress, "/gamehub");
        var turnUpdates = new[]
        {
            new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously),
            new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var timeoutEventIndex = 0;
        await using var connection = new HubConnectionBuilder()
            .WithUrl(hubUrl, options => options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler())
            .Build();
        connection.On<JsonElement>("TurnStateChanged", update =>
        {
            if (update.GetProperty("timedOutRole").ValueKind == JsonValueKind.Null)
            {
                return;
            }

            var index = Interlocked.Increment(ref timeoutEventIndex) - 1;
            if (index < turnUpdates.Length)
            {
                turnUpdates[index].TrySetResult(update);
            }
        });

        await connection.StartAsync();
        await connection.InvokeAsync("JoinRoom", creator.RoomCode, creator.PlayerId);

        var roomStore = _factory.Services.GetRequiredService<GameRoomStore>();
        roomStore.ExecuteAtomic(creator.RoomCode, room =>
        {
            room.TurnDeadlineAt = DateTime.UtcNow.AddSeconds(-1);
            return true;
        });
        var expiredQuestion = await client.PostAsJsonAsync($"/api/rooms/{creator.RoomCode}/questions", new AskRoomQuestionRequest
        {
            PlayerId = creator.PlayerId,
            QuestionText = "Too late?"
        });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, expiredQuestion.StatusCode);

        var askTimeout = await turnUpdates[0].Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("creator", askTimeout.GetProperty("timedOutRole").GetString());
        Assert.Equal("joiner", askTimeout.GetProperty("currentTurnRole").GetString());
        Assert.NotEqual(JsonValueKind.Null, askTimeout.GetProperty("turnDeadlineAt").ValueKind);

        var questionResponse = await client.PostAsJsonAsync($"/api/rooms/{creator.RoomCode}/questions", new AskRoomQuestionRequest
        {
            PlayerId = joiner.PlayerId,
            QuestionText = "Is it fluffy?"
        });
        questionResponse.EnsureSuccessStatusCode();
        var questionState = await questionResponse.Content.ReadFromJsonAsync<JsonElement>();
        var answerDeadline = DateTimeOffset.Parse(questionState.GetProperty("turnDeadlineAt").GetString()!);
        Assert.InRange((answerDeadline - DateTimeOffset.UtcNow).TotalSeconds, 50, GameRoom.TurnDurationSeconds);

        roomStore.ExecuteAtomic(creator.RoomCode, room =>
        {
            room.TurnDeadlineAt = DateTime.UtcNow.AddSeconds(-1);
            return true;
        });
        var expiredAnswer = await client.PostAsJsonAsync($"/api/rooms/{creator.RoomCode}/answers", new AnswerRoomQuestionRequest
        {
            PlayerId = creator.PlayerId,
            IsTrue = false
        });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, expiredAnswer.StatusCode);

        var answerTimeout = await turnUpdates[1].Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("creator", answerTimeout.GetProperty("timedOutRole").GetString());
        Assert.Equal("creator", answerTimeout.GetProperty("currentTurnRole").GetString());
        Assert.Equal(JsonValueKind.Null, answerTimeout.GetProperty("pendingQuestion").ValueKind);

        var finalStateResponse = await client.GetAsync($"/api/rooms/{creator.RoomCode}/state?playerId={creator.PlayerId}");
        finalStateResponse.EnsureSuccessStatusCode();
        var finalState = await finalStateResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Playing", finalState.GetProperty("status").GetString());
        Assert.Equal("creator", finalState.GetProperty("currentTurnRole").GetString());
        Assert.Equal(JsonValueKind.Null, finalState.GetProperty("pendingQuestion").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, finalState.GetProperty("turnDeadlineAt").ValueKind);
    }
}
