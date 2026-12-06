using Microsoft.Extensions.Options;
using TinyUrl.Application.Abstractions;
using TinyUrl.Application.DTOs;
using TinyUrl.Application.Services;
using TinyUrl.Domain.Entities;
using TinyUrl.Domain.Exceptions;
using TinyUrl.Infrastructure.Security;

namespace TinyUrl.UnitTests;

public sealed class AuthServiceTests
{
    private static AuthService CreateSut(
        out FakeUserRepository userRepo,
        out FakeRefreshTokenRepository tokenRepo)
    {
        userRepo = new FakeUserRepository();
        tokenRepo = new FakeRefreshTokenRepository();
        var hasher = new Pbkdf2PasswordHasher();
        var jwtGenerator = new JwtTokenGenerator(Options.Create(new JwtSettings
        {
            Issuer = "TinyUrl.Tests",
            Audience = "TinyUrl.Clients",
            SecretKey = "super-secret-signing-key-for-unit-tests-min-32-chars!",
            AccessTokenExpirationMinutes = 15,
            RefreshTokenExpirationDays = 7
        }));

        return new AuthService(userRepo, tokenRepo, hasher, jwtGenerator);
    }

    [Fact]
    public async Task RegisterAsync_Should_Create_User_And_Return_Token_Pair()
    {
        var sut = CreateSut(out var userRepo, out var tokenRepo);

        var result = await sut.RegisterAsync(new RegisterRequest("Architect@Example.com", "StrongPass123!"));

        Assert.False(string.IsNullOrWhiteSpace(result.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(result.RefreshToken));
        Assert.Single(userRepo.Users);
        Assert.Equal("architect@example.com", userRepo.Users[0].Email);
        Assert.Single(tokenRepo.Tokens);
    }

    [Fact]
    public async Task RefreshAsync_Should_Rotate_Token_And_Detect_Reuse_Attack()
    {
        var sut = CreateSut(out _, out var tokenRepo);
        var initial = await sut.RegisterAsync(new RegisterRequest("user@example.com", "StrongPass123!"));

        // 1. Geçerli yenileme (Rotation): Eski token iptal edilir, yeni token üretilir
        var rotated = await sut.RefreshAsync(new RefreshTokenRequest(initial.RefreshToken));
        Assert.NotEqual(initial.RefreshToken, rotated.RefreshToken);
        Assert.Equal(2, tokenRepo.Tokens.Count);
        Assert.True(tokenRepo.Tokens[0].IsRevoked);
        Assert.False(tokenRepo.Tokens[1].IsRevoked);

        // 2. Saldırı senaryosu: Çalınan eski token tekrar kullanılıyor!
        await Assert.ThrowsAsync<AuthenticationDomainException>(() =>
            sut.RefreshAsync(new RefreshTokenRequest(initial.RefreshToken)));

        // Ailedeki yeni token (Tokens[1]) da güvenlik gereği iptal edilmiş olmalı
        Assert.True(tokenRepo.Tokens[1].IsRevoked);
    }

    private sealed class FakeUserRepository : IUserRepository
    {
        public List<User> Users { get; } = [];

        public Task<bool> ExistsByEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default)
            => Task.FromResult(Users.Any(u => u.Email == normalizedEmail));

        public Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default)
            => Task.FromResult(Users.FirstOrDefault(u => u.Email == normalizedEmail));

        public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Users.FirstOrDefault(u => u.Id == id));

        public Task AddAsync(User user, CancellationToken cancellationToken = default)
        {
            Users.Add(user);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeRefreshTokenRepository : IRefreshTokenRepository
    {
        public List<RefreshToken> Tokens { get; } = [];

        public Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
            => Task.FromResult(Tokens.FirstOrDefault(t => t.TokenHash == tokenHash));

        public Task AddAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default)
        {
            Tokens.Add(refreshToken);
            return Task.CompletedTask;
        }

        public Task RevokeFamilyAsync(Guid familyId, DateTime revokedAtUtc, string reason, CancellationToken cancellationToken = default)
        {
            foreach (var token in Tokens.Where(t => t.FamilyId == familyId && !t.IsRevoked))
            {
                token.Revoke(revokedAtUtc, reason);
            }
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}