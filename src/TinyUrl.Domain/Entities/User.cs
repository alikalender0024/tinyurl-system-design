using TinyUrl.Domain.Exceptions;

namespace TinyUrl.Domain.Entities;

public sealed class User
{
    public const int MaxEmailLength = 256;

    public Guid Id { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }

    private User() { }

    private User(Guid id, string email, string passwordHash, DateTime createdAtUtc)
    {
        Id = id;
        Email = email;
        PasswordHash = passwordHash;
        CreatedAtUtc = createdAtUtc;
    }

    public static User Create(string email, string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(email))
            throw new DomainException("E-posta adresi boş olamaz.");

        var normalizedEmail = NormalizeEmail(email);

        if (normalizedEmail.Length > MaxEmailLength || !normalizedEmail.Contains('@'))
            throw new DomainException("Geçerli bir e-posta adresi giriniz.");

        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new DomainException("Şifre özeti (hash) boş olamaz.");

        // Guid.CreateVersion7() zaman sıralı (time-ordered) UUID üretir;
        // PostgreSQL B-Tree indekslerinde rastgele UUIDv4 kaynaklı sayfa bölünmelerini (fragmentation) önler.
        return new User(Guid.CreateVersion7(), normalizedEmail, passwordHash, DateTime.UtcNow);
    }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}