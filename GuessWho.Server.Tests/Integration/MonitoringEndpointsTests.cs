using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using GuessWho.Server.Models;
using Microsoft.AspNetCore.Mvc.Testing;

namespace GuessWho.Server.Tests.Integration;

[Collection("IntegrationTests")]
public sealed class MonitoringEndpointsTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public MonitoringEndpointsTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task HealthChecks_And_Metrics_ExposeStatusAndIncrementDomainCounters()
    {
        var client = _factory.CreateClient();

        var liveRes = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, liveRes.StatusCode);

        var readyRes = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, readyRes.StatusCode);

        var createRes = await client.PostAsJsonAsync("/api/rooms", new CreateRoomRequest
        {
            PlayerName = "MetricHost",
            MaxPlayers = 2,
            GameMode = "Classic"
        });
        createRes.EnsureSuccessStatusCode();
        var host = (await createRes.Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

        var joinRes = await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/join", new JoinRoomRequest
        {
            Code = host.RoomCode,
            PlayerName = "MetricGuest"
        });
        joinRes.EnsureSuccessStatusCode();
        var guest = (await joinRes.Content.ReadFromJsonAsync<RoomMembershipResponse>())!;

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

        (await client.PostAsJsonAsync($"/api/rooms/{host.RoomCode}/guess", new GuessRoomCardRequest
        {
            PlayerId = host.PlayerId,
            CardId = c1
        })).EnsureSuccessStatusCode();

        var metricsRes = await client.GetAsync("/metrics");
        Assert.Equal(HttpStatusCode.OK, metricsRes.StatusCode);
        var metricsText = await metricsRes.Content.ReadAsStringAsync();

        Assert.True(
            metricsText.Contains("guesswho_rooms_created_total", StringComparison.Ordinal),
            $"Metric 'guesswho_rooms_created_total' not found in /metrics output:\n{metricsText}");
        Assert.True(
            metricsText.Contains("guesswho_guesses_submitted_total", StringComparison.Ordinal),
            $"Metric 'guesswho_guesses_submitted_total' not found in /metrics output:\n{metricsText}");

        var roomsCreated = SumMetric(metricsText, "guesswho_rooms_created_total");
        var guessesSubmitted = SumMetric(metricsText, "guesswho_guesses_submitted_total");

        Assert.True(roomsCreated >= 1, $"Expected guesswho_rooms_created_total >= 1, got {roomsCreated}");
        Assert.True(guessesSubmitted >= 1, $"Expected guesswho_guesses_submitted_total >= 1, got {guessesSubmitted}");
    }

    private static double SumMetric(string prometheusText, string metricName)
    {
        double sum = 0;
        foreach (var line in prometheusText.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith('#') || !line.StartsWith(metricName, StringComparison.Ordinal))
            {
                continue;
            }

            var match = Regex.Match(line, @"\s([0-9]+(?:\.[0-9]+)?(?:e[+-]?[0-9]+)?)\s*$", RegexOptions.IgnoreCase);
            if (match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var val))
            {
                sum += val;
            }
        }

        return sum;
    }
}