using TinyUrl.Application.Abstractions;
using TinyUrl.Application.DTOs;
using TinyUrl.Application.Services;
using TinyUrl.Domain.Entities;

namespace TinyUrl.UnitTests;

public sealed class UrlShortenerServiceTests
{
    [Fact]
    public async Task ShortenAsync_Should_Persist_Url_And_Return_Encoded_ShortCode()
    {
        var fakeRepo = new FakeShortUrlRepository(startingId: 1_000_000);
        var service = new UrlShortenerService(fakeRepo);

        var response = await service.ShortenAsync(
            new ShortenUrlRequest("https://github.com/donnemartin/system-design-primer"));

        Assert.Equal("4c92", response.ShortCode);
        Assert.Equal("https://github.com/donnemartin/system-design-primer", response.OriginalUrl);
        Assert.Equal(2, fakeRepo.SaveChangesCallCount);
    }

    [Fact]
    public async Task ResolveOriginalUrlAsync_Should_Return_OriginalUrl_When_Code_Exists()
    {
        var fakeRepo = new FakeShortUrlRepository(startingId: 1_000_000);
        var service = new UrlShortenerService(fakeRepo);
        var created = await service.ShortenAsync(new ShortenUrlRequest("https://dotnet.microsoft.com"));

        var resolvedUrl = await service.ResolveOriginalUrlAsync(created.ShortCode);

        Assert.Equal("https://dotnet.microsoft.com", resolvedUrl);
        Assert.Equal(1, fakeRepo.GetByIdCallCount);
    }

    [Theory]
    [InlineData("favicon.ico")]
    [InlineData("invalid!code")]
    [InlineData("zzzzzzzzzzzzzzzz")] // 16 karakter -> long taşması
    public async Task ResolveOriginalUrlAsync_Should_ShortCircuit_Without_Database_Call_For_Invalid_Code(string invalidCode)
    {
        var fakeRepo = new FakeShortUrlRepository();
        var service = new UrlShortenerService(fakeRepo);

        var resolvedUrl = await service.ResolveOriginalUrlAsync(invalidCode);

        Assert.Null(resolvedUrl);
        Assert.Equal(0, fakeRepo.GetByIdCallCount); // Veritabanına hiç gidilmediğinin kanıtı
    }

    private sealed class FakeShortUrlRepository(long startingId = 1_000_000) : IShortUrlRepository
    {
        private readonly Dictionary<long, ShortUrl> _store = [];
        private readonly List<ShortUrl> _pending = [];
        private long _nextId = startingId;

        public int SaveChangesCallCount { get; private set; }
        public int GetByIdCallCount { get; private set; }

        public Task<ShortUrl?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
        {
            GetByIdCallCount++;
            _store.TryGetValue(id, out var entity);
            return Task.FromResult(entity);
        }

        public Task AddAsync(ShortUrl shortUrl, CancellationToken cancellationToken = default)
        {
            _pending.Add(shortUrl);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCallCount++;
            foreach (var entity in _pending)
            {
                if (entity.Id == 0)
                {
                    long assignedId = _nextId++;
                    typeof(ShortUrl).GetProperty(nameof(ShortUrl.Id))!
                        .SetValue(entity, assignedId);
                    _store[assignedId] = entity;
                }
            }
            _pending.Clear();
            return Task.CompletedTask;
        }
    }
}