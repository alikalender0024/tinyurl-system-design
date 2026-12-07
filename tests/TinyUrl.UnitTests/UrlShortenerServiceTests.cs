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
        Assert.Equal(1, fakeRepo.SaveChangesCallCount);
    }

    [Fact]
    public async Task DeleteUserUrlAsync_Should_Forbid_Deleting_Another_Users_Url()
    {
        var fakeRepo = new FakeShortUrlRepository(startingId: 1_000_000);
        var service = new UrlShortenerService(fakeRepo);
        var ownerId = Guid.CreateVersion7();
        var attackerId = Guid.CreateVersion7();

        var created = await service.ShortenAsync(
            new ShortenUrlRequest("https://dotnet.microsoft.com"),
            ownerId);

        var forbiddenResult = await service.DeleteUserUrlAsync(attackerId, created.ShortCode);
        var deletedResult = await service.DeleteUserUrlAsync(ownerId, created.ShortCode);

        Assert.Equal(DeleteUrlResult.Forbidden, forbiddenResult);
        Assert.Equal(DeleteUrlResult.Deleted, deletedResult);
    }

    [Fact]
    public async Task ResolveOriginalUrlAsync_Should_Return_OriginalUrl_When_Code_Exists()
    {
        var fakeRepo = new FakeShortUrlRepository(startingId: 1_000_000);
        var service = new UrlShortenerService(fakeRepo);
        var created = await service.ShortenAsync(new ShortenUrlRequest("https://dotnet.microsoft.com"));

        var resolvedUrl = await service.ResolveOriginalUrlAsync(created.ShortCode);

        Assert.Equal("https://dotnet.microsoft.com/", resolvedUrl);
        Assert.Equal(1, fakeRepo.GetByIdCallCount);
    }

    [Theory]
    [InlineData("favicon.ico")]
    [InlineData("invalid!code")]
    [InlineData("zzzzzzzzzzzzzzzz")]
    public async Task ResolveOriginalUrlAsync_Should_ShortCircuit_Without_Database_Call_For_Invalid_Code(string invalidCode)
    {
        var fakeRepo = new FakeShortUrlRepository();
        var service = new UrlShortenerService(fakeRepo);

        var resolvedUrl = await service.ResolveOriginalUrlAsync(invalidCode);

        Assert.Null(resolvedUrl);
        Assert.Equal(0, fakeRepo.GetByIdCallCount);
    }

    private sealed class FakeShortUrlRepository(long startingId = 1_000_000) : IShortUrlRepository
    {
        private readonly Dictionary<long, ShortUrl> _store = [];
        private readonly List<ShortUrl> _pending = [];
        private long _nextId = startingId;

        public int SaveChangesCallCount { get; private set; }
        public int GetByIdCallCount { get; private set; }

        public Task<long> GetNextIdAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(_nextId++);

        public Task<ShortUrl?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
        {
            GetByIdCallCount++;
            _store.TryGetValue(id, out var entity);
            return Task.FromResult(entity);
        }

        public Task<IReadOnlyList<ShortUrl>> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<ShortUrl> result = _store.Values
                .Where(x => x.UserId == userId)
                .OrderByDescending(x => x.CreatedAtUtc)
                .ToList();
            return Task.FromResult(result);
        }

        public Task AddAsync(ShortUrl shortUrl, CancellationToken cancellationToken = default)
        {
            _pending.Add(shortUrl);
            return Task.CompletedTask;
        }

        public void Remove(ShortUrl shortUrl) => _store.Remove(shortUrl.Id);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCallCount++;
            foreach (var entity in _pending)
            {
                long id = entity.Id;
                if (id == 0)
                {
                    id = _nextId++;
                    typeof(ShortUrl).GetProperty(nameof(ShortUrl.Id))!
                        .SetValue(entity, id);
                }

                _store[id] = entity;
            }
            _pending.Clear();
            return Task.CompletedTask;
        }
    }
}