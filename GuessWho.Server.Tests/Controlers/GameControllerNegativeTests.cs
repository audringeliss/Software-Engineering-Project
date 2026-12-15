using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using GuessWho.Server.Services;
using GuessWho.Server.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;


namespace GuessWho.Server.Tests.Controllers;

[Collection("SequentialGameState")]
public sealed class GameControllerNegativeTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public GameControllerNegativeTests(WebApplicationFactory<Program> factory)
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

    [Theory]
    [InlineData("", "card-1")]
    [InlineData("   ", "card-1")]
    [InlineData("animals", "")]
    [InlineData("animals", "   ")]
    [InlineData("", "")]
    public async Task StartGame_MissingOrWhitespaceCategoryOrTargetId_ReturnsBadRequest(string category, string targetId)
    {
        ResetGameState();
        var client = _factory.CreateClient();

        var url = $"/api/game/start?category={Uri.EscapeDataString(category)}&targetId={Uri.EscapeDataString(targetId)}";
        var res = await client.PostAsync(url, null);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task StartGame_UnknownCategoryWithNoCards_ReturnsNotFound()
    {
        ResetGameState();
        var client = _factory.CreateClient();

        var res = await client.PostAsync("/api/game/start?category=unknown_category_xyz&targetId=card-1", null);

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task StartGame_TargetIdNotInCategoryBoard_ReturnsBadRequest()
    {
        ResetGameState();
        var client = _factory.CreateClient();

        var cardsRes = await client.GetAsync("/api/cards?category=animals");
        cardsRes.EnsureSuccessStatusCode();
        var cardsJson = await cardsRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(cardsJson.GetArrayLength() > 0);

        var res = await client.PostAsync("/api/game/start?category=animals&targetId=does-not-exist-999", null);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task AskQuestion_BeforeGameStartsOrEmptyBoard_ReturnsBadRequest()
    {
        ResetGameState();
        var client = _factory.CreateClient();

        var res = await client.PostAsJsonAsync("/api/game/ask", new { QuestionText = "Does it fly?" });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task AskQuestion_MalformedOrEmptyJsonBody_ReturnsBadRequest()
    {
        ResetGameState();
        var client = _factory.CreateClient();

        using var invalidJson = new StringContent("{ invalid-json", Encoding.UTF8, "application/json");
        var badJsonRes = await client.PostAsync("/api/game/ask", invalidJson);
        Assert.Equal(HttpStatusCode.BadRequest, badJsonRes.StatusCode);

        using var emptyBody = new StringContent(string.Empty, Encoding.UTF8, "application/json");
        var emptyBodyRes = await client.PostAsync("/api/game/ask", emptyBody);
        Assert.Equal(HttpStatusCode.BadRequest, emptyBodyRes.StatusCode);
    }

    [Fact]
    public async Task AnswerQuestion_BeforeGameStarts_ReturnsBadRequest()
    {
        ResetGameState();
        var client = _factory.CreateClient();

        var resTrue = await client.PostAsync("/api/game/answer?isTrue=true", null);
        Assert.Equal(HttpStatusCode.BadRequest, resTrue.StatusCode);

        var resFalse = await client.PostAsync("/api/game/answer?isTrue=false", null);
        Assert.Equal(HttpStatusCode.BadRequest, resFalse.StatusCode);
    }

    [Fact]
    public async Task AnswerQuestion_WhenPendingAttributeMissing_ReturnsBadRequest()
    {
        ResetGameState();
        var client = _factory.CreateClient();

        var cardsJson = await (await client.GetAsync("/api/cards?category=animals")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(cardsJson.GetArrayLength() > 0);

        foreach (var card in cardsJson.EnumerateArray())
        {
            var id = card.GetProperty("id").GetString();
            if (string.IsNullOrWhiteSpace(id)) continue;

            var startRes = await client.PostAsync($"/api/game/start?category=animals&targetId={Uri.EscapeDataString(id)}", null);
            if (startRes.IsSuccessStatusCode)
            {
                var answerRes = await client.PostAsync("/api/game/answer?isTrue=true", null);
                Assert.Equal(HttpStatusCode.BadRequest, answerRes.StatusCode);
                return;
            }
        }

        Assert.Fail("Expected at least one valid card ID in 'animals' to start a game.");
    }

    [Fact]
    public async Task StartGame_CaseSensitiveTargetId_ReturnsBadRequest()
    {
        ResetGameState();
        var client = _factory.CreateClient();

        var cardsJson = await (await client.GetAsync("/api/cards?category=animals")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(cardsJson.GetArrayLength() > 0);

        var firstId = cardsJson[0].GetProperty("id").GetString()!;
        var invertedCaseId = firstId == firstId.ToUpperInvariant()
            ? firstId.ToLowerInvariant()
            : firstId.ToUpperInvariant();

        if (invertedCaseId == firstId)
        {
            invertedCaseId = firstId + "_UPPER";
        }

        var res = await client.PostAsync($"/api/game/start?category=animals&targetId={Uri.EscapeDataString(invertedCaseId)}", null);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task StartGame_RestartOverActiveGame_ResetsPendingQuestionAndAttribute()
    {
        ResetGameState();
        var client = _factory.CreateClient();

        var cardsJson = await (await client.GetAsync("/api/cards?category=animals")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(cardsJson.GetArrayLength() >= 2);

        var id1 = cardsJson[0].GetProperty("id").GetString()!;
        var id2 = cardsJson[1].GetProperty("id").GetString()!;

        (await client.PostAsync($"/api/game/start?category=animals&targetId={Uri.EscapeDataString(id1)}", null))
            .EnsureSuccessStatusCode();

        using (var scope = _factory.Services.CreateScope())
        {
            var state = scope.ServiceProvider.GetRequiredService<GameState>();
            state.PendingQuestion = "Old question?";
            state.PendingAttribute = "old_attr";
        }

        var restartRes = await client.PostAsync($"/api/game/start?category=animals&targetId={Uri.EscapeDataString(id2)}", null);
        restartRes.EnsureSuccessStatusCode();

        var stateRes = await (await client.GetAsync("/api/game/state")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(stateRes.GetProperty("targetSelected").GetBoolean());
        Assert.Equal(JsonValueKind.Null, stateRes.GetProperty("pendingQuestion").ValueKind);

        var answerRes = await client.PostAsync("/api/game/answer?isTrue=true", null);
        Assert.Equal(HttpStatusCode.BadRequest, answerRes.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnswerQuestion_WithPendingAttribute_FiltersBothTrueAndFalseBranches(bool isTrue)
    {
        ResetGameState();
        var client = _factory.CreateClient();

        var cardsJson = await (await client.GetAsync("/api/cards?category=animals")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(cardsJson.GetArrayLength() > 0);
        var id = cardsJson[0].GetProperty("id").GetString()!;

        (await client.PostAsync($"/api/game/start?category=animals&targetId={Uri.EscapeDataString(id)}", null))
            .EnsureSuccessStatusCode();

        string? attr = null;
        using (var scope = _factory.Services.CreateScope())
        {
            var state = scope.ServiceProvider.GetRequiredService<GameState>();
            attr = state.Board.FirstOrDefault()?.Attributes.FirstOrDefault() ?? "fur";
            state.PendingQuestion = "Has attribute?";
            state.PendingAttribute = attr;
        }

        var answerRes = await client.PostAsync($"/api/game/answer?isTrue={isTrue.ToString().ToLowerInvariant()}", null);
        answerRes.EnsureSuccessStatusCode();

        var returnedCards = await answerRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Array, returnedCards.ValueKind);
        Assert.True(returnedCards.GetArrayLength() > 0);
    }

    [Fact]
    public async Task AskThenAnswer_ClearsPendingQuestionAndReturnsCards()
    {
        ResetGameState();
        var client = _factory.CreateClient();

        var cardsJson = await (await client.GetAsync("/api/cards?category=animals")).Content.ReadFromJsonAsync<JsonElement>();
        var id = cardsJson[0].GetProperty("id").GetString()!;
        (await client.PostAsync($"/api/game/start?category=animals&targetId={Uri.EscapeDataString(id)}", null))
            .EnsureSuccessStatusCode();

        var askRes = await client.PostAsJsonAsync(
            "/api/game/ask",
            new QuestionRequest("Is it mammal?", "player-1", DateTime.UtcNow));
        askRes.EnsureSuccessStatusCode();

        var stateMid = await (await client.GetAsync("/api/game/state")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Is it mammal?", stateMid.GetProperty("pendingQuestion").GetString());

        using (var scope = _factory.Services.CreateScope())
        {
            var state = scope.ServiceProvider.GetRequiredService<GameState>();
            state.PendingAttribute = state.Board.FirstOrDefault()?.Attributes.FirstOrDefault() ?? "mammal";
        }

        var ansRes = await client.PostAsync("/api/game/answer?isTrue=true", null);
        ansRes.EnsureSuccessStatusCode();

        var stateAfter = await (await client.GetAsync("/api/game/state")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, stateAfter.GetProperty("pendingQuestion").ValueKind);
    }
}