using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GuessWho.Server.Controllers;
using Microsoft.AspNetCore.Mvc.Testing;

namespace GuessWho.Server.Tests.Integration;

[Collection("IntegrationTests")]
public sealed class AuthControllerNegativeTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public AuthControllerNegativeTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Register_WhitespaceFieldsAndDuplicateUsername_ReturnBadRequest()
    {
        var client = _factory.CreateClient();

        var blankRes = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = "   ",
            Email = "   ",
            Password = "   "
        });
        Assert.Equal(HttpStatusCode.BadRequest, blankRes.StatusCode);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var username = $"dupuser_{suffix}";

        var firstRes = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = username,
            Email = $"first_{suffix}@example.com",
            Password = "Password123!"
        });
        Assert.Equal(HttpStatusCode.OK, firstRes.StatusCode);

        // Duplicate username with a different email still hits the "already taken" branch
        var dupUsernameRes = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = username,
            Email = $"second_{suffix}@example.com",
            Password = "Password123!"
        });
        Assert.Equal(HttpStatusCode.BadRequest, dupUsernameRes.StatusCode);
    }

    [Fact]
    public async Task Login_UnknownEmailOrWrongPassword_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"login_{suffix}@example.com";
        var username = $"login_{suffix}";
        const string password = "Password123!";

        // Unknown email
        var unknownRes = await client.PostAsJsonAsync("/api/auth/login", new LoginDto
        {
            Email = $"missing_{suffix}@example.com",
            Password = password
        });
        Assert.Equal(HttpStatusCode.Unauthorized, unknownRes.StatusCode);

        // Register valid user, then attempt wrong password
        (await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = username,
            Email = email,
            Password = password
        })).EnsureSuccessStatusCode();

        var badPassRes = await client.PostAsJsonAsync("/api/auth/login", new LoginDto
        {
            Email = email,
            Password = "WrongPassword999!"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, badPassRes.StatusCode);

        // Valid login + Me endpoint
        var okLoginRes = await client.PostAsJsonAsync("/api/auth/login", new LoginDto
        {
            Email = email,
            Password = password
        });
        okLoginRes.EnsureSuccessStatusCode();
        var token = (await okLoginRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var meRes = await client.GetAsync("/api/auth/me");
        meRes.EnsureSuccessStatusCode();
        var meJson = await meRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(username, meJson.GetProperty("username").GetString());
    }

    [Fact]
    public void DtoValidationAttributes_RejectInvalidFormatsAndLengths()
    {
        var invalidRegister = new RegisterDto
        {
            Username = "bad-name!",
            Email = "not-an-email",
            Password = "123"
        };
        var regResults = new List<ValidationResult>();
        var regValid = Validator.TryValidateObject(
            invalidRegister,
            new ValidationContext(invalidRegister),
            regResults,
            validateAllProperties: true);

        Assert.False(regValid);
        Assert.NotEmpty(regResults);

        var invalidLogin = new LoginDto
        {
            Email = "not-an-email",
            Password = string.Empty
        };
        var loginResults = new List<ValidationResult>();
        var loginValid = Validator.TryValidateObject(
            invalidLogin,
            new ValidationContext(invalidLogin),
            loginResults,
            validateAllProperties: true);

        Assert.False(loginValid);
        Assert.NotEmpty(loginResults);
    }
}