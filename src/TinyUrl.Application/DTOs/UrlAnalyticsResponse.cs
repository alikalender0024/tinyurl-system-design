namespace TinyUrl.Application.DTOs;

public sealed record UrlAnalyticsResponse(
    string ShortCode,
    string OriginalUrl,
    DateTime CreatedAtUtc,
    long TotalClicks,
    long Last24HoursClicks,
    DateTime? LastClickedAtUtc,
    IReadOnlyList<AnalyticsBucket> TopReferers,
    IReadOnlyList<AnalyticsBucket> TopUserAgents,
    IReadOnlyList<DailyClickPoint> DailyClicks);

public sealed record AnalyticsBucket(string Name, long Count);

public sealed record DailyClickPoint(string Date, long Count);