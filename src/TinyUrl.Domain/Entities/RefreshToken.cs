using TinyUrl.Domain.Exceptions;

namespace TinyUrl.Domain.Entities;

public sealed class RefreshToken
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid FamilyId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public string? RevokedReason { get; private set; }
    public string? ReplacedByTokenHash { get; private set; }

    private RefreshToken() { }

    private RefreshToken(
        Guid id,
        Guid userId,
        Guid familyId,
        string tokenHash,
        DateTime expiresAtUtc,
        DateTime createdAtUtc)
    {
        Id = id;
        UserId = userId;
        FamilyId = familyId;
        TokenHash = tokenHash;
        ExpiresAtUtc = expiresAtUtc;
        CreatedAtUtc = createdAtUtc;
    }

    public static RefreshToken Issue(
        Guid userId,
        string tokenHash,
        DateTime expiresAtUtc,
        Guid? familyId = null)
    {
        if (userId == Guid.Empty)
            throw new DomainException("Geçersiz kullanıcı kimliği.");

        if (string.IsNullOrWhiteSpace(tokenHash))
            throw new DomainException("Token özeti (hash) boş olamaz.");

        var now = DateTime.UtcNow;
        if (expiresAtUtc <= now)
            throw new DomainException("Refresh token bitiş süresi gelecekte olmalıdır.");

        return new RefreshToken(
            Guid.CreateVersion7(),
            userId,
            familyId ?? Guid.CreateVersion7(),
            tokenHash,
            expiresAtUtc,
            now);
    }

    public bool IsRevoked => RevokedAtUtc is not null;

    public bool IsExpired(DateTime utcNow) => utcNow >= ExpiresAtUtc;

    public bool IsActive(DateTime utcNow) => !IsRevoked && !IsExpired(utcNow);

    public void Revoke(DateTime utcNow, string reason, string? replacedByTokenHash = null)
    {
        if (IsRevoked)
            return;

        RevokedAtUtc = utcNow;
        RevokedReason = reason;
        ReplacedByTokenHash = replacedByTokenHash;
    }
}