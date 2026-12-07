using TinyUrl.Application.Abstractions;
using TinyUrl.Application.DTOs;
using TinyUrl.Application.Services;
using TinyUrl.Domain.Entities;
using TinyUrl.Domain.Primitives;

namespace TinyUrl.UnitTests;

public sealed class UrlAnalyticsServiceTests
{
    private static ShortUrl BuildShortUrl(long id, string code, Guid ownerId)
    {
        var shortUrl = ShortUrl.Create("https://dotnet.microsoft.com", ownerId);
        typeof(ShortUrl).GetProperty(nameof(ShortUrl.Id))?.SetValue(shortUrl, id);
        var shortCodeProp = typeof(ShortUrl).GetProperty(nameof(ShortUrl.ShortCode));
        if (shortCodeProp is { CanWrite: true })
            shortCodeProp.SetValue(shortUrl, code);

        return shortUrl;
    }

    [Fact]
    public async Task GetAnalyticsAsync_Should_Return_Forbidden_When_Requester_Is_Not_Owner()
    {
        const long id = 100_000L;
        string code = Base62Encoder.Encode(id);
        var ownerId = Guid.CreateVersion7();
        var otherUserId = Guid.CreateVersion7();
        var shortUrl = BuildShortUrl(id, code, ownerId);

        var sut = new UrlAnalyticsService(
            new FakeShortUrlRepository(shortUrl),
            new FakeClickEventRepository());

        var result = await sut.GetAnalyticsAsync(otherUserId, code);

        Assert.Equal(UrlAnalyticsStatus.Forbidden, result.Status);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task GetAnalyticsAsync_Should_Return_Metrics_For_Owner()
    {
        const long id = 100_000L;
        string code = Base62Encoder.Encode(id);
        var ownerId = Guid.CreateVersion7();
        var shortUrl = BuildShortUrl(id, code, ownerId);

        var sut = new UrlAnalyticsService(
            new FakeShortUrlRepository(shortUrl),
            new FakeClickEventRepository());

        var result = await sut.GetAnalyticsAsync(ownerId, code);

        Assert.Equal(UrlAnalyticsStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(42, result.Data!.TotalClicks);
        Assert.Equal(code, result.Data.ShortCode);
    }

    private sealed class FakeShortUrlRepository(ShortUrl entity) : IShortUrlRepository
    {
        public Task<long> GetNextIdAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(entity.Id + 1);

        public Task<ShortUrl?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
            => Task.FromResult<ShortUrl?>(entity.Id == id ? entity : null);

        public Task<IReadOnlyList<ShortUrl>> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ShortUrl>>([entity]);

        public Task AddAsync(ShortUrl shortUrl, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public void Remove(ShortUrl shortUrl) { }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class FakeClickEventRepository : IClickEventRepository
    {
        public Task AddAsync(ClickEvent clickEvent, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task AddRangeAsync(IEnumerable<ClickEvent> clickEvents, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<ClickAnalyticsMetrics> GetMetricsAsync(
            string shortCode,
            DateTime last24HoursSinceUtc,
            DateTime dailySinceUtc,
            CancellationToken cancellationToken = default)
            => Task.FromResult(new ClickAnalyticsMetrics(
                TotalClicks: 42,
                Last24HoursClicks: 12,
                LastClickedAtUtc: DateTime.UtcNow,
                TopReferers: [new AnalyticsBucket("Direct", 30)],
                TopUserAgents: [new AnalyticsBucket("Mozilla/5.0", 42)],
                DailyClicks: [new DailyClickPoint("2026-12-07", 42)]));
    }
}
