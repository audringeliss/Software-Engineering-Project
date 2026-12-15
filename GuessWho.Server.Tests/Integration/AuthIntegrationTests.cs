using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GuessWho.Server.Controllers;
using GuessWho.Server.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace GuessWho.Server.Tests.Integration;

[Collection("IntegrationTests")]
public class AuthIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public AuthIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Get_NonExistentEndpoint_ReturnsNotFound()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/invalid-endpoint");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RegisterLoginMeAndStats_EndToEndFlow_ReturnsAuthenticatedProfileAndStats()
    {
        var client = _factory.CreateClient();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"user_{suffix}@example.com";
        var username = $"user_{suffix}";
        const string password = "Password123!";

        // 1. Unauthenticated /me and /player-stats/me return 401
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/player-stats/me")).StatusCode);

        // 2. Register
        var registerRes = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = username,
            Email = email,
            Password = password
        });
        Assert.Equal(HttpStatusCode.OK, registerRes.StatusCode);

        // 3. Duplicate email returns 400
        var dupRes = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = $"{username}_2",
            Email = email,
            Password = password
        });
        Assert.Equal(HttpStatusCode.BadRequest, dupRes.StatusCode);

        // 4. Login & attach bearer token
        var loginRes = await client.PostAsJsonAsync("/api/auth/login", new LoginDto
        {
            Email = email,
            Password = password
        });
        loginRes.EnsureSuccessStatusCode();
        var loginPayload = await loginRes.Content.ReadFromJsonAsync<JsonElement>();
        var accessToken = loginPayload.GetProperty("accessToken").GetString()!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        // 5. GET /api/auth/me
        var meRes = await client.GetAsync("/api/auth/me");
        meRes.EnsureSuccessStatusCode();
        var mePayload = await meRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(username, mePayload.GetProperty("username").GetString());

        // 6. GET /api/player-stats/me
        var statsRes = await client.GetAsync("/api/player-stats/me");
        statsRes.EnsureSuccessStatusCode();
        var stats = await statsRes.Content.ReadFromJsonAsync<PlayerStatsResponse>();
        Assert.NotNull(stats);
        Assert.Equal(0, stats.GamesPlayed);
    }

    [Fact]
    public async Task AuthenticatedMatchCompletion_UpdatesPlayerStatsMeEndpoint()
    {
        var hostClient = _factory.CreateClient();
        var guestClient = _factory.CreateClient();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var hostToken = await RegisterAndLoginAsync(hostClient, $"host_{suffix}", $"host_{suffix}@example.com", "Password123!");
        var guestToken = await RegisterAndLoginAsync(guestClient, $"guest_{suffix}", $"guest_{suffix}@example.com", "Password123!");

        hostClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", hostToken);
        guestClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", guestToken);

        var host = (await (await hostClient.PostAsJsonAsync("/api/rooms", new CreateRoomRequest { PlayerName = "AuthHost" }))
            .Content.ReadFromJsonAsync<RoomMembershipResponse>())!;
        var guest = (await (await guestClient.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "AuthGuest"
        })).Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        (await hostClient.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/propose", new ProposeCategoryRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals"
        })).EnsureSuccessStatusCode();
        (await guestClient.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/category/respond", new RespondCategoryRequest
        {
            PlayerId = guest.PlayerId,
            Accept = true
        })).EnsureSuccessStatusCode();

        var state = await (await hostClient.GetAsync($"/api/rooms/{host.RoomCode}/state?playerId={host.PlayerId}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var c0 = state.GetProperty("board")[0].GetProperty("id").GetString()!;
        var c1 = state.GetProperty("board")[1].GetProperty("id").GetString()!;

        (await hostClient.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = host.PlayerId,
            Category = "animals",
            TargetId = c0
        })).EnsureSuccessStatusCode();
        (await guestClient.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/select-target", new SelectTargetRequest
        {
            PlayerId = guest.PlayerId,
            Category = "animals",
            TargetId = c1
        })).EnsureSuccessStatusCode();

        (await hostClient.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRoomCardRequest
        {
            PlayerId = host.PlayerId,
            CardId = c1
        })).EnsureSuccessStatusCode();

        var hostStats = await (await hostClient.GetAsync("/api/player-stats/me")).Content.ReadFromJsonAsync<PlayerStatsResponse>();
        var guestStats = await (await guestClient.GetAsync("/api/player-stats/me")).Content.ReadFromJsonAsync<PlayerStatsResponse>();

        Assert.NotNull(hostStats);
        Assert.Equal(1, hostStats.GamesPlayed);
        Assert.Equal(1, hostStats.Wins);

        Assert.NotNull(guestStats);
        Assert.Equal(1, guestStats.GamesPlayed);
        Assert.Equal(0, guestStats.Wins);
    }

    private static async Task<string> RegisterAndLoginAsync(HttpClient client, string username, string email, string password)
    {
        (await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = username,
            Email = email,
            Password = password
        })).EnsureSuccessStatusCode();

        var loginRes = await client.PostAsJsonAsync("/api/auth/login", new LoginDto
        {
            Email = email,
            Password = password
        });
        loginRes.EnsureSuccessStatusCode();
        var payload = await loginRes.Content.ReadFromJsonAsync<JsonElement>();
        return payload.GetProperty("accessToken").GetString()!;
    }
}