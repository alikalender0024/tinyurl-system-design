using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using TinyUrl.Application.Abstractions.Caching;

namespace TinyUrl.Infrastructure.Caching;

public sealed class RedisCacheService(
    IConnectionMultiplexer connectionMultiplexer,
    ILogger<RedisCacheService> logger) : ICacheService
{
    private static readonly TimeSpan CircuitBreakDuration = TimeSpan.FromSeconds(15);
    private long _circuitOpenUntilTicks;

    private bool IsCircuitOpen => DateTime.UtcNow.Ticks < Interlocked.Read(ref _circuitOpenUntilTicks);

    private void TripCircuit(Exception ex, string operation, string key)
    {
        long openUntil = DateTime.UtcNow.Add(CircuitBreakDuration).Ticks;
        Interlocked.Exchange(ref _circuitOpenUntilTicks, openUntil);
        logger.LogWarning(ex, "Redis {Operation} hatası — Devre kesici 15 sn açıldı (Fail-Fast). Key: {Key}", operation, key);
    }

    public async Task<string?> GetStringAsync(string key, CancellationToken cancellationToken = default)
    {
        if (IsCircuitOpen)
            return null;

        try
        {
            var db = connectionMultiplexer.GetDatabase();
            var value = await db.StringGetAsync(key);
            return value.HasValue ? value.ToString() : null;
        }
        catch (RedisException ex)
        {
            TripCircuit(ex, "okuma", key);
            return null;
        }
    }

    public async Task SetStringAsync(string key, string value, TimeSpan expiry, CancellationToken cancellationToken = default)
    {
        if (IsCircuitOpen)
            return;

        try
        {
            var db = connectionMultiplexer.GetDatabase();
            await db.StringSetAsync(key, value, expiry);
        }
        catch (RedisException ex)
        {
            TripCircuit(ex, "yazma", key);
        }
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        if (IsCircuitOpen)
            return;

        try
        {
            var db = connectionMultiplexer.GetDatabase();
            await db.KeyDeleteAsync(key);
        }
        catch (RedisException ex)
        {
            TripCircuit(ex, "silme", key);
        }
    }
}