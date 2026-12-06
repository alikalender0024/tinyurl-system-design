using Microsoft.Extensions.Logging.Abstractions;
using TinyUrl.Application.Abstractions;
using TinyUrl.Application.Abstractions.Caching;
using TinyUrl.Application.Decorators;
using TinyUrl.Application.DTOs;

namespace TinyUrl.UnitTests;

public sealed class CachingUrlShortenerDecoratorTests
{
    [Fact]
    public async Task ResolveOriginalUrlAsync_Should_Populate_Cache_On_Miss_And_Serve_From_Cache_On_Hit()
    {
        var inner = new SpyUrlShortenerService("https://dotnet.microsoft.com");
        var cache = new InMemoryFakeCache();
        var sut = new CachingUrlShortenerDecorator(inner, cache, NullLogger<CachingUrlShortenerDecorator>.Instance);

        // 1. İstek -> Cache Miss (Inner servis 1 kez çağrılır)
        var first = await sut.ResolveOriginalUrlAsync("4c92");
        // 2. İstek -> Cache Hit (Inner servis tekrar çağrılmaz)
        var second = await sut.ResolveOriginalUrlAsync("4c92");

        Assert.Equal("https://dotnet.microsoft.com", first);
        Assert.Equal("https://dotnet.microsoft.com", second);
        Assert.Equal(1, inner.ResolveCallCount);
    }

    [Fact]
    public async Task ResolveOriginalUrlAsync_Should_Use_Negative_Caching_For_Missing_Code()
    {
        var inner = new SpyUrlShortenerService(null);
        var cache = new InMemoryFakeCache();
        var sut = new CachingUrlShortenerDecorator(inner, cache, NullLogger<CachingUrlShortenerDecorator>.Instance);

        var first = await sut.ResolveOriginalUrlAsync("4c92");
        var second = await sut.ResolveOriginalUrlAsync("4c92");

        Assert.Null(first);
        Assert.Null(second);
        Assert.Equal(1, inner.ResolveCallCount);
    }

    [Fact]
    public async Task DeleteUserUrlAsync_Should_Invalidate_Cached_Entry()
    {
        var inner = new SpyUrlShortenerService("https://dotnet.microsoft.com");
        var cache = new InMemoryFakeCache();
        var sut = new CachingUrlShortenerDecorator(inner, cache, NullLogger<CachingUrlShortenerDecorator>.Instance);

        await sut.ResolveOriginalUrlAsync("4c92");
        Assert.True(cache.ContainsKey("url:code:4c92"));

        await sut.DeleteUserUrlAsync(Guid.CreateVersion7(), "4c92");
        Assert.False(cache.ContainsKey("url:code:4c92"));
    }

    private sealed class InMemoryFakeCache : ICacheService
    {
        private readonly Dictionary<string, string> _store = [];

        public bool ContainsKey(string key) => _store.ContainsKey(key);

        public Task<string?> GetStringAsync(string key, CancellationToken cancellationToken = default)
            => Task.FromResult(_store.GetValueOrDefault(key));

        public Task SetStringAsync(string key, string value, TimeSpan expiry, CancellationToken cancellationToken = default)
        {
            _store[key] = value;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            _store.Remove(key);
            return Task.CompletedTask;
        }
    }

    private sealed class SpyUrlShortenerService(string? urlToReturn) : IUrlShortenerService
    {
        public int ResolveCallCount { get; private set; }

        public Task<ShortenUrlResponse> ShortenAsync(ShortenUrlRequest request, Guid? userId = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new ShortenUrlResponse("4c92", request.OriginalUrl, DateTime.UtcNow));

        public Task<string?> ResolveOriginalUrlAsync(string shortCode, CancellationToken cancellationToken = default)
        {
            ResolveCallCount++;
            return Task.FromResult(urlToReturn);
        }

        public Task<IReadOnlyList<ShortenUrlResponse>> GetUserUrlsAsync(Guid userId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ShortenUrlResponse>>([]);

        public Task<DeleteUrlResult> DeleteUserUrlAsync(Guid userId, string shortCode, CancellationToken cancellationToken = default)
            => Task.FromResult(DeleteUrlResult.Deleted);
    }
}