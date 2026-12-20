using System.Net.Http.Json;
using GuessWho.Server.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace GuessWho.Server.Tests.Integration;

[Collection("IntegrationTests")]
public sealed class GameHubTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public GameHubTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GameHub_CanConnectAndDisconnectCleanly()
    {
        var server = _factory.Server;
        var hubUrl = new Uri(server.BaseAddress, "/gamehub"); // Adjust if your MapHub route in Program.cs differs

        await using var connection = new HubConnectionBuilder()
            .WithUrl(hubUrl, options =>
            {
                options.HttpMessageHandlerFactory = _ => server.CreateHandler();
            })
            .Build();

        await connection.StartAsync();
        Assert.Equal(HubConnectionState.Connected, connection.State);

        await connection.StopAsync();
        Assert.Equal(HubConnectionState.Disconnected, connection.State);
    }

    [Fact]
    public async Task RoomChat_BroadcastsOnlyToMembersOfTheRoom()
    {
        var client = _factory.CreateClient();
        var host = await CreateRoomAsync(client, "Host");
        var guest = await JoinRoomAsync(client, host.RoomCode, "Guest");
        var otherRoom = await CreateRoomAsync(client, "Other");
        var hostMessages = new TaskCompletionSource<ChatMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var guestMessages = new TaskCompletionSource<ChatMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var otherMessages = new TaskCompletionSource<ChatMessage>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var hostConnection = CreateConnection(hostMessages, "/gamehub");
        await using var guestConnection = CreateConnection(guestMessages, "/gamehub");
        await using var otherConnection = CreateConnection(otherMessages, "/gamehub");

        await Task.WhenAll(hostConnection.StartAsync(), guestConnection.StartAsync(), otherConnection.StartAsync());
        await Task.WhenAll(
            hostConnection.InvokeAsync("JoinRoom", host.RoomCode, host.PlayerId),
            guestConnection.InvokeAsync("JoinRoom", guest.RoomCode, guest.PlayerId),
            otherConnection.InvokeAsync("JoinRoom", otherRoom.RoomCode, otherRoom.PlayerId));
        await Assert.ThrowsAsync<HubException>(() =>
            otherConnection.InvokeAsync("JoinRoom", host.RoomCode, otherRoom.PlayerId));

        await hostConnection.InvokeAsync("SendRoomMessage", host.RoomCode, host.PlayerId, "Hello room", "all");

        var received = await Task.WhenAll(
            hostMessages.Task.WaitAsync(TimeSpan.FromSeconds(5)),
            guestMessages.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.All(received, message =>
        {
            Assert.Equal("Host", message.SenderName);
            Assert.Equal("Hello room", message.Text);
            Assert.NotEqual(default, message.SentAt);
        });

        await Task.Delay(250);
        Assert.False(otherMessages.Task.IsCompleted);
    }

    [Fact]
    public async Task RoomChat_RejectsEmptyOrOversizedMessages()
    {
        var client = _factory.CreateClient();
        var membership = await CreateRoomAsync(client, "Host");
        var messageReceived = new TaskCompletionSource<ChatMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var connection = CreateConnection(messageReceived, "/gamehub");
        await connection.StartAsync();
        await connection.InvokeAsync("JoinRoom", membership.RoomCode, membership.PlayerId);

        var emptyException = await Assert.ThrowsAsync<HubException>(() =>
            connection.InvokeAsync("SendRoomMessage", membership.RoomCode, membership.PlayerId, "  ", "all"));
        var oversizedException = await Assert.ThrowsAsync<HubException>(() =>
            connection.InvokeAsync("SendRoomMessage", membership.RoomCode, membership.PlayerId, new string('x', 501), "all"));

        Assert.Contains("empty", emptyException.Message);
        Assert.Contains("500", oversizedException.Message);
        Assert.False(messageReceived.Task.IsCompleted);
    }

    private HubConnection CreateConnection(TaskCompletionSource<ChatMessage> messages, string path)
    {
        var hubUrl = new Uri(_factory.Server.BaseAddress, path);
        var connection = new HubConnectionBuilder()
            .WithUrl(hubUrl, options => options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler())
            .Build();
        connection.On<ChatMessage>("RoomMessage", message => messages.TrySetResult(message));
        return connection;
    }

    private async Task<RoomMembershipResponse> CreateRoomAsync(HttpClient client, string playerName)
    {
        var response = await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest { PlayerName = playerName });
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Room creation failed: {await response.Content.ReadAsStringAsync()}");
        }

        return (await response.Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
    }

    private async Task<RoomMembershipResponse> JoinRoomAsync(HttpClient client, string roomCode, string playerName)
    {
        var response = await client.PostAsJsonAsync($"/api/rooms/{roomCode}/join", new JoinRoomRequest
        {
            Code = roomCode,
            PlayerName = playerName
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
    }

    [Fact]
    public async Task SubmitGuess_ValidWinningGuess_BroadcastsGameOverEvent()
    {
        var client = _factory.CreateClient();
        var host = await CreateRoomAsync(client, "Host");
        var guest = await JoinRoomAsync(client, host.RoomCode, "Guest");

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
            .Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var hostTarget = state.GetProperty("board")[0].GetProperty("id").GetString()!;
        var guestTarget = state.GetProperty("board")[1].GetProperty("id").GetString()!;

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            TargetId = hostTarget
        })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = guest.PlayerId,
            Category = "animals",
            TargetId = guestTarget
        })).EnsureSuccessStatusCode();

        var gameOverTcs = new TaskCompletionSource<System.Text.Json.JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        var guessResultTcs = new TaskCompletionSource<System.Text.Json.JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);

        var hubUrl = new Uri(_factory.Server.BaseAddress, "/gamehub");
        await using var hostConn = new HubConnectionBuilder()
            .WithUrl(hubUrl, o => o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler())
            .Build();
        await using var guestConn = new HubConnectionBuilder()
            .WithUrl(hubUrl, o => o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler())
            .Build();

        hostConn.On<System.Text.Json.JsonElement>("GameOver", payload => gameOverTcs.TrySetResult(payload));
        guestConn.On<System.Text.Json.JsonElement>("GuessResult", payload => guessResultTcs.TrySetResult(payload));

        await Task.WhenAll(hostConn.StartAsync(), guestConn.StartAsync());
        await Task.WhenAll(
            hostConn.InvokeAsync("JoinRoom", host.RoomCode, host.PlayerId),
            guestConn.InvokeAsync("JoinRoom", host.RoomCode, guest.PlayerId));

        // Out-of-turn guess from guest sends GuessResult { Success = false }
        await guestConn.InvokeAsync("SubmitGuess", host.RoomCode, guest.PlayerId, hostTarget, host.PlayerId);
        var failedGuess = await guessResultTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(failedGuess.GetProperty("success").GetBoolean());

        // Valid winning guess from host broadcasts GameOver
        await hostConn.InvokeAsync("SubmitGuess", host.RoomCode, host.PlayerId, guestTarget, guest.PlayerId);
        var gameOver = await gameOverTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(host.PlayerId, gameOver.GetProperty("winnerPlayerId").GetString());
        Assert.Equal("creator", gameOver.GetProperty("winnerRole").GetString());
    }

    private sealed record ChatMessage(string SenderName, string Text, DateTime SentAt);
}