using TinyUrl.Application.Abstractions;
using TinyUrl.Application.DTOs;
using TinyUrl.Domain.Entities;
using TinyUrl.Domain.Primitives;

namespace TinyUrl.Application.Services;

public sealed class UrlShortenerService(IShortUrlRepository repository) : IUrlShortenerService
{
    public async Task<ShortenUrlResponse> ShortenAsync(
        ShortenUrlRequest request,
        CancellationToken cancellationToken = default)
    {
        // 1. Domain doğrulamasından geçir (URL formatı, uzunluk ve http/https protokol kontrolü)
        var shortUrl = ShortUrl.Create(request.OriginalUrl);

        // 2. Veritabanına ekleyip PostgreSQL Sequence üzerinden benzersiz Id üret
        await repository.AddAsync(shortUrl, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        // 3. Üretilen Id'yi Base62 kısa koda dönüştür ve kalıcı hale getir
        shortUrl.AssignShortCode();
        await repository.SaveChangesAsync(cancellationToken);

        return new ShortenUrlResponse(
            shortUrl.ShortCode,
            shortUrl.OriginalUrl,
            shortUrl.CreatedAtUtc);
    }

    public async Task<string?> ResolveOriginalUrlAsync(
        string shortCode,
        CancellationToken cancellationToken = default)
    {
        // 1. Geçersiz karakter veya taşma varsa veritabanına hiç dokunma
        if (!Base62Encoder.TryDecode(shortCode, out long id))
            return null;

        // 2. Doğrudan Primary Key (bigint) üzerinden kaydı getir
        var shortUrl = await repository.GetByIdAsync(id, cancellationToken);

        return shortUrl?.OriginalUrl;
    }
}