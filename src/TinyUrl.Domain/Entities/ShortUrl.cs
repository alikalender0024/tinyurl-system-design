using System.Globalization;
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
        string normalizedUrl = ValidateAndNormalize(originalUrl, userId);
        return new ShortUrl(normalizedUrl, userId, DateTime.UtcNow);
    }

    public static ShortUrl CreateWithId(long id, string originalUrl, Guid? userId = null)
    {
        if (id <= 0)
            throw new DomainException("Kısa kod üretilmeden önce geçerli bir veritabanı ID'si atanmalıdır.");

        string normalizedUrl = ValidateAndNormalize(originalUrl, userId);
        return new ShortUrl(id, normalizedUrl, Base62Encoder.Encode(id), userId, DateTime.UtcNow);
    }

    public static bool TryNormalizeHttpUrl(string? rawUrl, out string normalizedUrl)
    {
        normalizedUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(rawUrl))
            return false;

        string trimmed = rawUrl.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        string asciiHost;
        try
        {
            asciiHost = new IdnMapping().GetAscii(uri.IdnHost);
        }
        catch (ArgumentException)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(asciiHost))
            return false;

        string candidate;
        try
        {
            var builder = new UriBuilder(uri) { Host = asciiHost };
            candidate = builder.Uri.AbsoluteUri;
        }
        catch (UriFormatException)
        {
            return false;
        }

        if (!IsValidAsciiRedirectTarget(candidate))
            return false;

        normalizedUrl = candidate;
        return true;
    }

    public static bool IsValidAsciiRedirectTarget(string? url)
    {
        if (string.IsNullOrEmpty(url))
            return false;

        foreach (char c in url)
        {
            // HTTP Location başlığında yalnızca yazdırılabilir ASCII karakterlere izin ver
            if (c < 0x21 || c > 0x7E)
                return false;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
               && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    private static string ValidateAndNormalize(string originalUrl, Guid? userId)
    {
        if (string.IsNullOrWhiteSpace(originalUrl))
            throw new DomainException("Orijinal URL boş olamaz.");

        if (userId.HasValue && userId.Value == Guid.Empty)
            throw new DomainException("Geçersiz kullanıcı kimliği.");

        if (!TryNormalizeHttpUrl(originalUrl, out string normalizedUrl))
            throw new DomainException("Yalnızca geçerli HTTP veya HTTPS adresleri kısaltılabilir.");

        if (normalizedUrl.Length > MaxUrlLength)
            throw new DomainException($"URL uzunluğu en fazla {MaxUrlLength} karakter olabilir.");

        return normalizedUrl;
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