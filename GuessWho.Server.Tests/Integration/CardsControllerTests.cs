using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace GuessWho.Server.Tests.Integration;

[Collection("IntegrationTests")]
public sealed class CardsControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public CardsControllerTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetCategories_ReturnsAvailableCategoryNames()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/cards/categories");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var categories = await response.Content.ReadFromJsonAsync<string[]>();
        Assert.NotNull(categories);
        Assert.Contains("animals", categories, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetCards_ValidCategory_ReturnsJsonCardList()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/cards?category=animals");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cards = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Array, cards.ValueKind);
        Assert.NotEmpty(cards.EnumerateArray());
    }

    [Fact]
    public async Task GetCards_MissingOrUnknownCategory_ReturnsBadRequestOrNotFound()
    {
        var client = _factory.CreateClient();

        var missingRes = await client.GetAsync("/api/cards?category=");
        Assert.Equal(HttpStatusCode.BadRequest, missingRes.StatusCode);

        var unknownRes = await client.GetAsync("/api/cards?category=does_not_exist_123");
        Assert.Equal(HttpStatusCode.NotFound, unknownRes.StatusCode);
    }

    [Theory]
    [InlineData("../appsettings")]
    [InlineData("..\\appsettings")]
    [InlineData("../Data/animals")]
    public async Task GetCards_CategoryOutsideTheDataFolder_ReturnsNotFound(string category)
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync($"/api/cards?category={Uri.EscapeDataString(category)}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetCards_AbsolutePath_ReturnsNotFound()
    {
        var client = _factory.CreateClient();
        var path = Path.Combine(Directory.GetCurrentDirectory(), "appsettings");

        var response = await client.GetAsync($"/api/cards?category={Uri.EscapeDataString(path)}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetCards_EveryListedCategory_CanBeLoaded()
    {
        var client = _factory.CreateClient();
        var categories = await client.GetFromJsonAsync<string[]>("/api/cards/categories");

        foreach (var category in categories!)
        {
            var response = await client.GetAsync($"/api/cards?category={Uri.EscapeDataString(category)}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }
}