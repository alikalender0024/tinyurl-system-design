using Microsoft.Extensions.Logging;
using TinyUrl.Application.Abstractions;
using TinyUrl.Application.Abstractions.Caching;
using TinyUrl.Application.DTOs;
using TinyUrl.Domain.Primitives;

namespace TinyUrl.Application.Decorators;

public sealed class CachingUrlShortenerDecorator(
    IUrlShortenerService inner,
    ICacheService cache,
    ILogger<CachingUrlShortenerDecorator> logger) : IUrlShortenerService
{
    private const string NegativeCacheSentinel = "__NOT_FOUND__";
    private static readonly TimeSpan BasePositiveTtl = TimeSpan.FromHours(1);
    private static readonly TimeSpan NegativeCacheTtl = TimeSpan.FromSeconds(30);
    private const int MaxJitterSeconds = 300;

    public async Task<ShortenUrlResponse> ShortenAsync(
        ShortenUrlRequest request,
        Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var response = await inner.ShortenAsync(request, userId, cancellationToken);

        // Olası eski negative-cache kalıntısını temizle
        await cache.RemoveAsync(GetCacheKey(response.ShortCode), cancellationToken);

        return response;
    }

    public async Task<string?> ResolveOriginalUrlAsync(
        string shortCode,
        CancellationToken cancellationToken = default)
    {
        // 1. Geçersiz Base62 sözdizimini (/favicon.ico vb.) Redis'e bile sormadan O(1) süresinde reddet
        if (!Base62Encoder.TryDecode(shortCode, out _))
            return null;

        string cacheKey = GetCacheKey(shortCode);

        // 2. Cache-Aside Okuma
        string? cachedValue = await cache.GetStringAsync(cacheKey, cancellationToken);
        if (cachedValue is not null)
        {
            if (cachedValue == NegativeCacheSentinel)
            {
                logger.LogDebug("Negative Cache HIT. ShortCode: {ShortCode}", shortCode);
                return null;
            }

            logger.LogDebug("Cache HIT. ShortCode: {ShortCode}", shortCode);
            return cachedValue;
        }

        // 3. Cache MISS -> İç katmandan (LoggingDecorator -> PostgreSQL) getir
        logger.LogDebug("Cache MISS. ShortCode: {ShortCode}", shortCode);
        string? originalUrl = await inner.ResolveOriginalUrlAsync(shortCode, cancellationToken);

        // 4. Sonucu TTL + Jitter ile Redis'e yaz
        if (originalUrl is null)
        {
            await cache.SetStringAsync(cacheKey, NegativeCacheSentinel, NegativeCacheTtl, cancellationToken);
            return null;
        }

        TimeSpan jitter = TimeSpan.FromSeconds(Random.Shared.Next(0, MaxJitterSeconds));
        await cache.SetStringAsync(cacheKey, originalUrl, BasePositiveTtl + jitter, cancellationToken);

        return originalUrl;
    }

    public Task<IReadOnlyList<ShortenUrlResponse>> GetUserUrlsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
        => inner.GetUserUrlsAsync(userId, cancellationToken);

    public async Task<DeleteUrlResult> DeleteUserUrlAsync(
        Guid userId,
        string shortCode,
        CancellationToken cancellationToken = default)
    {
        var result = await inner.DeleteUserUrlAsync(userId, shortCode, cancellationToken);

        if (result == DeleteUrlResult.Deleted)
        {
            await cache.RemoveAsync(GetCacheKey(shortCode), cancellationToken);
            logger.LogInformation("Cache invalidated. ShortCode: {ShortCode}", shortCode);
        }

        return result;
    }

    private static string GetCacheKey(string shortCode) => $"url:code:{shortCode}";
}