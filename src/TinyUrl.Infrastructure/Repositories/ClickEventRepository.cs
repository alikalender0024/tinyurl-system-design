using Microsoft.EntityFrameworkCore;
using TinyUrl.Application.Abstractions;
using TinyUrl.Application.DTOs;
using TinyUrl.Domain.Entities;
using TinyUrl.Infrastructure.Persistence;

namespace TinyUrl.Infrastructure.Repositories;

public sealed class ClickEventRepository(AppDbContext dbContext) : IClickEventRepository
{
    public async Task AddAsync(ClickEvent clickEvent, CancellationToken cancellationToken = default)
    {
        dbContext.ClickEvents.Add(clickEvent);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task AddRangeAsync(IEnumerable<ClickEvent> clickEvents, CancellationToken cancellationToken = default)
    {
        dbContext.ClickEvents.AddRange(clickEvents);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<ClickAnalyticsMetrics> GetMetricsAsync(
        string shortCode,
        DateTime last24HoursSinceUtc,
        DateTime dailySinceUtc,
        CancellationToken cancellationToken = default)
    {
        var baseQuery = dbContext.ClickEvents
            .AsNoTracking()
            .Where(x => x.ShortCode == shortCode);

        long totalClicks = await baseQuery.LongCountAsync(cancellationToken);
        if (totalClicks == 0)
        {
            return new ClickAnalyticsMetrics(0, 0, null, [], [], []);
        }

        long last24HoursClicks = await baseQuery
            .LongCountAsync(x => x.ClickedAtUtc >= last24HoursSinceUtc, cancellationToken);

        DateTime? lastClickedAtUtc = await baseQuery
            .MaxAsync(x => (DateTime?)x.ClickedAtUtc, cancellationToken);

        var rawReferers = await baseQuery
            .GroupBy(x => x.Referer)
            .Select(g => new { Key = g.Key, Count = g.LongCount() })
            .OrderByDescending(x => x.Count)
            .Take(5)
            .ToListAsync(cancellationToken);

        var topReferers = rawReferers
            .Select(x => new AnalyticsBucket(x.Key ?? "Direct", x.Count))
            .ToList();

        var rawUserAgents = await baseQuery
            .GroupBy(x => x.UserAgent)
            .Select(g => new { Key = g.Key, Count = g.LongCount() })
            .OrderByDescending(x => x.Count)
            .Take(5)
            .ToListAsync(cancellationToken);

        var topUserAgents = rawUserAgents
            .Select(x => new AnalyticsBucket(x.Key ?? "Unknown", x.Count))
            .ToList();

        var recentTimestamps = await baseQuery
            .Where(x => x.ClickedAtUtc >= dailySinceUtc)
            .Select(x => x.ClickedAtUtc)
            .ToListAsync(cancellationToken);

        var dailyClicks = recentTimestamps
            .GroupBy(dt => dt.ToString("yyyy-MM-dd"))
            .OrderBy(g => g.Key)
            .Select(g => new DailyClickPoint(g.Key, g.LongCount()))
            .ToList();

        return new ClickAnalyticsMetrics(
            totalClicks,
            last24HoursClicks,
            lastClickedAtUtc,
            topReferers,
            topUserAgents,
            dailyClicks);
    }
}
