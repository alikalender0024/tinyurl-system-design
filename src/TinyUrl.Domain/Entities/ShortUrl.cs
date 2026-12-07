using TinyUrl.Domain.Exceptions;
using TinyUrl.Domain.Primitives;

namespace TinyUrl.Domain.Entities;

public sealed class ShortUrl
{
    public const int MaxUrlLength = 2048;

    public long Id { get; private set; }
    public Guid? UserId { get; private set; }
    public string OriginalUrl { get; private set; } = string.Empty;
    public string ShortCode { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }

    private ShortUrl() { }

    private ShortUrl(string originalUrl, Guid? userId, DateTime createdAtUtc)
    {
        OriginalUrl = originalUrl;
        UserId = userId;
        CreatedAtUtc = createdAtUtc;
    }

    private ShortUrl(long id, string originalUrl, string shortCode, Guid? userId, DateTime createdAtUtc)
    {
        Id = id;
        OriginalUrl = originalUrl;
        ShortCode = shortCode;
        UserId = userId;
        CreatedAtUtc = createdAtUtc;
    }

    public static ShortUrl Create(string originalUrl, Guid? userId = null)
    {
        string trimmedUrl = ValidateInput(originalUrl, userId);
        return new ShortUrl(trimmedUrl, userId, DateTime.UtcNow);
    }

    public static ShortUrl CreateWithId(long id, string originalUrl, Guid? userId = null)
    {
        if (id <= 0)
            throw new DomainException("Kısa kod üretilmeden önce geçerli bir veritabanı ID'si atanmalıdır.");

        string trimmedUrl = ValidateInput(originalUrl, userId);
        return new ShortUrl(id, trimmedUrl, Base62Encoder.Encode(id), userId, DateTime.UtcNow);
    }

    private static string ValidateInput(string originalUrl, Guid? userId)
    {
        if (string.IsNullOrWhiteSpace(originalUrl))
            throw new DomainException("Orijinal URL boş olamaz.");

        if (userId.HasValue && userId.Value == Guid.Empty)
            throw new DomainException("Geçersiz kullanıcı kimliği.");

        var trimmedUrl = originalUrl.Trim();

        if (trimmedUrl.Length > MaxUrlLength)
            throw new DomainException($"URL uzunluğu en fazla {MaxUrlLength} karakter olabilir.");

        if (!Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new DomainException("Yalnızca geçerli HTTP veya HTTPS adresleri kısaltılabilir.");
        }

        return trimmedUrl;
    }

    public void AssignShortCode()
    {
        if (Id <= 0)
            throw new DomainException("Kısa kod üretilmeden önce geçerli bir veritabanı ID'si atanmalıdır.");

        if (!string.IsNullOrEmpty(ShortCode))
            throw new DomainException("Bu kaydın kısa kodu zaten atanmış ve değiştirilemez.");

        ShortCode = Base62Encoder.Encode(Id);
    }
}