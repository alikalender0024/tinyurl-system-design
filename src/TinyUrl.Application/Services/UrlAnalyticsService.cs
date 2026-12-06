using TinyUrl.Application.Abstractions;
using TinyUrl.Application.DTOs;
using TinyUrl.Domain.Primitives;

namespace TinyUrl.Application.Services;

public sealed class UrlAnalyticsService(
    IShortUrlRepository shortUrlRepository,
    IClickEventRepository clickEventRepository) : IUrlAnalyticsService
{
    public async Task<UrlAnalyticsQueryResult> GetAnalyticsAsync(
        Guid userId,
        string shortCode,
        CancellationToken cancellationToken = default)
    {
        if (!Base62Encoder.TryDecode(shortCode, out long id))
            return new UrlAnalyticsQueryResult(UrlAnalyticsStatus.NotFound);

        var shortUrl = await shortUrlRepository.GetByIdAsync(id, cancellationToken);
        if (shortUrl is null)
            return new UrlAnalyticsQueryResult(UrlAnalyticsStatus.NotFound);

        if (shortUrl.UserId != userId)
            return new UrlAnalyticsQueryResult(UrlAnalyticsStatus.Forbidden);

        var nowUtc = DateTime.UtcNow;
        var metrics = await clickEventRepository.GetMetricsAsync(
            shortCode,
            last24HoursSinceUtc: nowUtc.AddHours(-24),
            dailySinceUtc: nowUtc.Date.AddDays(-6),
            cancellationToken);

        var response = new UrlAnalyticsResponse(
            ShortCode: shortUrl.ShortCode,
            OriginalUrl: shortUrl.OriginalUrl,
            CreatedAtUtc: shortUrl.CreatedAtUtc,
            TotalClicks: metrics.TotalClicks,
            Last24HoursClicks: metrics.Last24HoursClicks,
            LastClickedAtUtc: metrics.LastClickedAtUtc,
            TopReferers: metrics.TopReferers,
            TopUserAgents: metrics.TopUserAgents,
            DailyClicks: metrics.DailyClicks);

        return new UrlAnalyticsQueryResult(UrlAnalyticsStatus.Success, response);
    }
}
