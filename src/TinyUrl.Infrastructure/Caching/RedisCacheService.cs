using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using TinyUrl.Application.Abstractions.Caching;

namespace TinyUrl.Infrastructure.Caching;

public sealed class RedisCacheService(
    IConnectionMultiplexer connectionMultiplexer,
    ILogger<RedisCacheService> logger) : ICacheService
{
    public async Task<string?> GetStringAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            var db = connectionMultiplexer.GetDatabase();
            var value = await db.StringGetAsync(key);
            return value.HasValue ? value.ToString() : null;
        }
        catch (RedisException ex)
        {
            logger.LogWarning(ex, "Redis okuma hatası (Fail-Open aktif). Key: {Key}", key);
            return null;
        }
    }

    public async Task SetStringAsync(string key, string value, TimeSpan expiry, CancellationToken cancellationToken = default)
    {
        try
        {
            var db = connectionMultiplexer.GetDatabase();
            await db.StringSetAsync(key, value, expiry);
        }
        catch (RedisException ex)
        {
            logger.LogWarning(ex, "Redis yazma hatası (Fail-Open aktif). Key: {Key}", key);
        }
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            var db = connectionMultiplexer.GetDatabase();
            await db.KeyDeleteAsync(key);
        }
        catch (RedisException ex)
        {
            logger.LogWarning(ex, "Redis silme hatası (Fail-Open aktif). Key: {Key}", key);
        }
    }
}
