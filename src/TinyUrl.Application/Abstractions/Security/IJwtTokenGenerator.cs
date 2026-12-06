using TinyUrl.Domain.Entities;

namespace TinyUrl.Application.Abstractions.Security;

public sealed record AccessTokenResult(string Token, DateTime ExpiresAtUtc);

public interface IJwtTokenGenerator
{
    TimeSpan RefreshTokenLifetime { get; }
    AccessTokenResult GenerateAccessToken(User user);
    string GenerateRefreshToken();
    string HashRefreshToken(string rawRefreshToken);
}