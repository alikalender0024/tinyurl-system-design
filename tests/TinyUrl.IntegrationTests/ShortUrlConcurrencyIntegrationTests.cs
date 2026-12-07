using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using TinyUrl.Application.DTOs;
using TinyUrl.Application.Services;
using TinyUrl.Infrastructure.Persistence;
using TinyUrl.Infrastructure.Repositories;

namespace TinyUrl.IntegrationTests;

public sealed class ShortUrlConcurrencyIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("tinyurl_test")
        .WithUsername("tinyurl_user")
        .WithPassword("tinyurl_test_password")
        .Build();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        var options = CreateDbContextOptions();
        await using var dbContext = new AppDbContext(options);
        await dbContext.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task ShortenAsync_ConcurrentRequests_Should_All_Succeed_With_Unique_ShortCodes()
    {
        const int concurrency = 10;
        var options = CreateDbContextOptions();
        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(0, concurrency).Select(async i =>
        {
            await startGate.Task;

            await using var dbContext = new AppDbContext(options);
            var repository = new ShortUrlRepository(dbContext);
            var service = new UrlShortenerService(repository);

            return await service.ShortenAsync(
                new ShortenUrlRequest($"https://example.com/concurrent/{i}"));
        }).ToArray();

        startGate.SetResult();
        var responses = await Task.WhenAll(tasks);

        Assert.Equal(concurrency, responses.Length);
        Assert.All(responses, r => Assert.False(string.IsNullOrWhiteSpace(r.ShortCode)));
        Assert.Equal(concurrency, responses.Select(r => r.ShortCode).Distinct().Count());
    }

    private DbContextOptions<AppDbContext> CreateDbContextOptions()
    {
        return new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;
    }
}
