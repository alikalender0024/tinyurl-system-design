using TinyUrl.Application.Abstractions;
using TinyUrl.Application.DTOs;
using TinyUrl.Domain.Entities;
using TinyUrl.Domain.Primitives;

namespace TinyUrl.Application.Services;

public sealed class UrlShortenerService(IShortUrlRepository repository) : IUrlShortenerService
{
    public async Task<ShortenUrlResponse> ShortenAsync(
        ShortenUrlRequest request,
        Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var shortUrl = ShortUrl.Create(request.OriginalUrl, userId);

        await repository.AddAsync(shortUrl, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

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
        if (!Base62Encoder.TryDecode(shortCode, out long id))
            return null;

        var shortUrl = await repository.GetByIdAsync(id, cancellationToken);
        return shortUrl?.OriginalUrl;
    }

    public async Task<IReadOnlyList<ShortenUrlResponse>> GetUserUrlsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var urls = await repository.GetByUserIdAsync(userId, cancellationToken);

        return urls
            .Select(x => new ShortenUrlResponse(x.ShortCode, x.OriginalUrl, x.CreatedAtUtc))
            .ToList();
    }

    public async Task<DeleteUrlResult> DeleteUserUrlAsync(
        Guid userId,
        string shortCode,
        CancellationToken cancellationToken = default)
    {
        if (!Base62Encoder.TryDecode(shortCode, out long id))
            return DeleteUrlResult.NotFound;

        var shortUrl = await repository.GetByIdAsync(id, cancellationToken);
        if (shortUrl is null)
            return DeleteUrlResult.NotFound;

        // Sahiplik kontrolü (IDOR koruması): Başkasının linkini veya anonim linki silemez
        if (shortUrl.UserId != userId)
            return DeleteUrlResult.Forbidden;

        repository.Remove(shortUrl);
        await repository.SaveChangesAsync(cancellationToken);

        return DeleteUrlResult.Deleted;
    }
}