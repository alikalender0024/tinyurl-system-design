using TinyUrl.Domain.Exceptions;
using TinyUrl.Domain.Primitives;

namespace TinyUrl.Domain.Entities;

public sealed class ShortUrl
{
    public const int MaxUrlLength = 2048;

    public long Id { get; private set; }
    public string OriginalUrl { get; private set; } = string.Empty;
    public string ShortCode { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }

    // EF Core'un veritabanından nesne okurken (materialization) kullanması için parametresiz kurucu
    private ShortUrl() { }

    private ShortUrl(string originalUrl, DateTime createdAtUtc)
    {
        OriginalUrl = originalUrl;
        CreatedAtUtc = createdAtUtc;
    }

    public static ShortUrl Create(string originalUrl)
    {
        if (string.IsNullOrWhiteSpace(originalUrl))
            throw new DomainException("Orijinal URL boş olamaz.");

        var trimmedUrl = originalUrl.Trim();

        if (trimmedUrl.Length > MaxUrlLength)
            throw new DomainException($"URL uzunluğu en fazla {MaxUrlLength} karakter olabilir.");

        if (!Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new DomainException("Yalnızca geçerli HTTP veya HTTPS adresleri kısaltılabilir.");
        }

        return new ShortUrl(trimmedUrl, DateTime.UtcNow);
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