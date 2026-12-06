using TinyUrl.Application.Abstractions;
using TinyUrl.Application.Abstractions.Security;
using TinyUrl.Application.DTOs;
using TinyUrl.Domain.Entities;
using TinyUrl.Domain.Exceptions;

namespace TinyUrl.Application.Services;

public sealed class AuthService(
    IUserRepository userRepository,
    IRefreshTokenRepository refreshTokenRepository,
    IPasswordHasher passwordHasher,
    IJwtTokenGenerator jwtTokenGenerator) : IAuthService
{
    private const int MinPasswordLength = 8;

    public async Task<AuthResponse> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < MinPasswordLength)
            throw new DomainException($"Şifre en az {MinPasswordLength} karakter olmalıdır.");

        var normalizedEmail = User.NormalizeEmail(request.Email ?? string.Empty);
        if (await userRepository.ExistsByEmailAsync(normalizedEmail, cancellationToken))
            throw new DomainException("Bu e-posta adresi zaten kayıtlı.");

        var passwordHash = passwordHasher.Hash(request.Password);
        var user = User.Create(normalizedEmail, passwordHash);

        await userRepository.AddAsync(user, cancellationToken);
        var response = await IssueTokenPairAsync(user, familyId: null, cancellationToken);
        await userRepository.SaveChangesAsync(cancellationToken);

        return response;
    }

    public async Task<AuthResponse> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = User.NormalizeEmail(request.Email ?? string.Empty);
        var user = await userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

        // Kullanıcı enumeration (e-posta keşfi) saldırısını önlemek için iki durumda da aynı hata mesajı döner
        if (user is null || !passwordHasher.Verify(request.Password ?? string.Empty, user.PasswordHash))
            throw new AuthenticationDomainException("E-posta adresi veya şifre hatalı.");

        var response = await IssueTokenPairAsync(user, familyId: null, cancellationToken);
        await refreshTokenRepository.SaveChangesAsync(cancellationToken);

        return response;
    }

    public async Task<AuthResponse> RefreshAsync(
        RefreshTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            throw new AuthenticationDomainException("Refresh token geçersiz.");

        var incomingHash = jwtTokenGenerator.HashRefreshToken(request.RefreshToken);
        var existingToken = await refreshTokenRepository.GetByTokenHashAsync(incomingHash, cancellationToken);

        if (existingToken is null)
            throw new AuthenticationDomainException("Refresh token geçersiz.");

        var now = DateTime.UtcNow;

        // REUSE DETECTION: Daha önce kullanılıp iptal edilmiş bir token tekrar gelirse çalınma şüphesi vardır.
        // Bu oturum zincirindeki (FamilyId) TÜM aktif token'ları anında iptal et.
        if (existingToken.IsRevoked)
        {
            await refreshTokenRepository.RevokeFamilyAsync(
                existingToken.FamilyId,
                now,
                "Revoked refresh token reuse detected",
                cancellationToken);
            await refreshTokenRepository.SaveChangesAsync(cancellationToken);

            throw new AuthenticationDomainException("Güvenlik ihlali tespit edildi: Oturum sonlandırıldı.");
        }

        if (existingToken.IsExpired(now))
            throw new AuthenticationDomainException("Oturum süresi dolmuş. Lütfen tekrar giriş yapın.");

        var user = await userRepository.GetByIdAsync(existingToken.UserId, cancellationToken);
        if (user is null)
            throw new AuthenticationDomainException("Kullanıcı hesabı bulunamadı.");

        // ROTATION: Eski token'ı iptal et ve aynı FamilyId altında yeni token çifti üret
        var newRawRefreshToken = jwtTokenGenerator.GenerateRefreshToken();
        var newRefreshTokenHash = jwtTokenGenerator.HashRefreshToken(newRawRefreshToken);
        var newRefreshExpiresAt = now.Add(jwtTokenGenerator.RefreshTokenLifetime);

        existingToken.Revoke(now, "Rotated", replacedByTokenHash: newRefreshTokenHash);

        var replacementEntity = RefreshToken.Issue(
            user.Id,
            newRefreshTokenHash,
            newRefreshExpiresAt,
            existingToken.FamilyId);

        await refreshTokenRepository.AddAsync(replacementEntity, cancellationToken);
        await refreshTokenRepository.SaveChangesAsync(cancellationToken);

        var accessToken = jwtTokenGenerator.GenerateAccessToken(user);

        return new AuthResponse(
            accessToken.Token,
            accessToken.ExpiresAtUtc,
            newRawRefreshToken,
            newRefreshExpiresAt);
    }

    public async Task RevokeAsync(string rawRefreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
            return;

        var tokenHash = jwtTokenGenerator.HashRefreshToken(rawRefreshToken);
        var existingToken = await refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);

        if (existingToken is not null && !existingToken.IsRevoked)
        {
            existingToken.Revoke(DateTime.UtcNow, "User logout");
            await refreshTokenRepository.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<AuthResponse> IssueTokenPairAsync(
        User user,
        Guid? familyId,
        CancellationToken cancellationToken)
    {
        var accessToken = jwtTokenGenerator.GenerateAccessToken(user);
        var rawRefreshToken = jwtTokenGenerator.GenerateRefreshToken();
        var refreshTokenHash = jwtTokenGenerator.HashRefreshToken(rawRefreshToken);
        var refreshExpiresAt = DateTime.UtcNow.Add(jwtTokenGenerator.RefreshTokenLifetime);

        var refreshTokenEntity = RefreshToken.Issue(
            user.Id,
            refreshTokenHash,
            refreshExpiresAt,
            familyId);

        await refreshTokenRepository.AddAsync(refreshTokenEntity, cancellationToken);

        return new AuthResponse(
            accessToken.Token,
            accessToken.ExpiresAtUtc,
            rawRefreshToken,
            refreshExpiresAt);
    }
}