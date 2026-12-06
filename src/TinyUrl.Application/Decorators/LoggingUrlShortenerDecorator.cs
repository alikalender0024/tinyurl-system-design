using System.Diagnostics;
using Microsoft.Extensions.Logging;
using TinyUrl.Application.Abstractions;
using TinyUrl.Application.DTOs;

namespace TinyUrl.Application.Decorators;

public sealed class LoggingUrlShortenerDecorator(
    IUrlShortenerService inner,
    ILogger<LoggingUrlShortenerDecorator> logger) : IUrlShortenerService
{
    public async Task<ShortenUrlResponse> ShortenAsync(
        ShortenUrlRequest request,
        Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        long startTimestamp = Stopwatch.GetTimestamp();

        var response = await inner.ShortenAsync(request, userId, cancellationToken);

        double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
        logger.LogInformation(
            "URL kısaltıldı. ShortCode: {ShortCode}, UserId: {UserId}, Süre: {ElapsedMs:F2} ms",
            response.ShortCode,
            userId?.ToString() ?? "anonymous",
            elapsedMs);

        return response;
    }

    public async Task<string?> ResolveOriginalUrlAsync(
        string shortCode,
        CancellationToken cancellationToken = default)
    {
        long startTimestamp = Stopwatch.GetTimestamp();

        var originalUrl = await inner.ResolveOriginalUrlAsync(shortCode, cancellationToken);

        double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
        logger.LogInformation(
            "Yönlendirme çözümlendi. ShortCode: {ShortCode}, Bulundu: {Found}, Süre: {ElapsedMs:F2} ms",
            shortCode,
            originalUrl is not null,
            elapsedMs);

        return originalUrl;
    }

    public async Task<IReadOnlyList<ShortenUrlResponse>> GetUserUrlsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        long startTimestamp = Stopwatch.GetTimestamp();

        var urls = await inner.GetUserUrlsAsync(userId, cancellationToken);

        double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
        logger.LogInformation(
            "Kullanıcı linkleri listelendi. UserId: {UserId}, Adet: {Count}, Süre: {ElapsedMs:F2} ms",
            userId,
            urls.Count,
            elapsedMs);

        return urls;
    }

    public async Task<DeleteUrlResult> DeleteUserUrlAsync(
        Guid userId,
        string shortCode,
        CancellationToken cancellationToken = default)
    {
        long startTimestamp = Stopwatch.GetTimestamp();

        var result = await inner.DeleteUserUrlAsync(userId, shortCode, cancellationToken);

        double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
        logger.LogInformation(
            "Kullanıcı link silme işlemi tamamlandı. UserId: {UserId}, ShortCode: {ShortCode}, Sonuç: {Result}, Süre: {ElapsedMs:F2} ms",
            userId,
            shortCode,
            result,
            elapsedMs);

        return result;
    }
}