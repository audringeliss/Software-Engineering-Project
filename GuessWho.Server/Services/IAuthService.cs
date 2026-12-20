using GuessWho.Server.Contracts;

namespace GuessWho.Server.Services;

public sealed record AuthOperationResult(
    bool Succeeded,
    int StatusCode,
    string Message,
    string? Username = null,
    string? AccessToken = null);

public interface IAuthService
{
    Task<AuthOperationResult> RegisterAsync(RegisterDto dto, CancellationToken cancellationToken = default);
    Task<AuthOperationResult> LoginAsync(LoginDto dto, CancellationToken cancellationToken = default);
}
