using System.Security.Claims;
using GuessWho.Server.Contracts;
using GuessWho.Server.Database;
using GuessWho.Server.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GuessWho.Server.Services;

public sealed class AuthService : IAuthService
{
    private readonly AppDbContext _context;
    private readonly IOptionsMonitor<BearerTokenOptions> _bearerTokenOptions;
    private readonly TimeProvider _timeProvider;
    private readonly IPasswordHasher<User> _passwordHasher;

    public AuthService(
        AppDbContext context,
        IOptionsMonitor<BearerTokenOptions> bearerTokenOptions,
        TimeProvider? timeProvider = null,
        IPasswordHasher<User>? passwordHasher = null)
    {
        _context = context;
        _bearerTokenOptions = bearerTokenOptions;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _passwordHasher = passwordHasher ?? new PasswordHasher<User>();
    }

    public async Task<AuthOperationResult> RegisterAsync(
        RegisterDto dto,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(dto.Username) ||
            string.IsNullOrWhiteSpace(dto.Email) ||
            string.IsNullOrWhiteSpace(dto.Password))
        {
            return new AuthOperationResult(false, 400, "All fields are required.");
        }

        var exists = await _context.Users.AnyAsync(
            u => u.Email == dto.Email || u.Username == dto.Username,
            cancellationToken);

        if (exists)
        {
            return new AuthOperationResult(false, 400, "Username or Email is already taken.");
        }

        var user = new User
        {
            Username = dto.Username,
            Email = dto.Email
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, dto.Password);

        _context.Users.Add(user);
        await _context.SaveChangesAsync(cancellationToken);

        return new AuthOperationResult(true, 200, "Registration successful!", user.Username);
    }

    public async Task<AuthOperationResult> LoginAsync(
        LoginDto dto,
        CancellationToken cancellationToken = default)
    {
        var user = await _context.Users.FirstOrDefaultAsync(
            u => u.Email == dto.Email,
            cancellationToken);

        if (user is null)
        {
            return new AuthOperationResult(false, 401, "Invalid email or password.");
        }

        var verifyResult = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, dto.Password);
        if (verifyResult == PasswordVerificationResult.Failed)
        {
            return new AuthOperationResult(false, 401, "Invalid email or password.");
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username)
        };

        var principal = new ClaimsPrincipal(
            new ClaimsIdentity(claims, BearerTokenDefaults.AuthenticationScheme));
        var options = _bearerTokenOptions.Get(BearerTokenDefaults.AuthenticationScheme);
        var properties = new AuthenticationProperties
        {
            ExpiresUtc = _timeProvider.GetUtcNow() + options.BearerTokenExpiration
        };
        var accessToken = options.BearerTokenProtector.Protect(
            new AuthenticationTicket(principal, properties, BearerTokenDefaults.AuthenticationScheme));

        return new AuthOperationResult(
            true,
            200,
            "Login successful!",
            user.Username,
            accessToken);
    }
}
