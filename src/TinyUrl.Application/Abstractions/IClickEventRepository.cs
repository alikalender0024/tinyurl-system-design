using TinyUrl.Application.DTOs;
using TinyUrl.Domain.Entities;

namespace TinyUrl.Application.Abstractions;

public interface IClickEventRepository
{
    Task AddAsync(ClickEvent clickEvent, CancellationToken cancellationToken = default);
    Task AddRangeAsync(IEnumerable<ClickEvent> clickEvents, CancellationToken cancellationToken = default);

    Task<ClickAnalyticsMetrics> GetMetricsAsync(
        string shortCode,
        DateTime last24HoursSinceUtc,
        DateTime dailySinceUtc,
        CancellationToken cancellationToken = default);
}

public sealed record ClickAnalyticsMetrics(
    long TotalClicks,
    long Last24HoursClicks,
    DateTime? LastClickedAtUtc,
    IReadOnlyList<AnalyticsBucket> TopReferers,
    IReadOnlyList<AnalyticsBucket> TopUserAgents,
    IReadOnlyList<DailyClickPoint> DailyClicks);