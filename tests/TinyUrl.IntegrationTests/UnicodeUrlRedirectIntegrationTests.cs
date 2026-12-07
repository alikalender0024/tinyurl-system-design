using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;
using TinyUrl.Application.Abstractions.Caching;
using TinyUrl.Application.Abstractions.Messaging;
using TinyUrl.Application.DTOs;
using TinyUrl.Domain.Primitives;
using TinyUrl.Infrastructure.Persistence;

namespace TinyUrl.IntegrationTests;

public sealed class UnicodeUrlRedirectIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("tinyurl_test")
        .WithUsername("tinyurl_user")
        .WithPassword("tinyurl_test_password")
        .Build();

    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        Environment.SetEnvironmentVariable(
            "ConnectionStrings__DefaultConnection", _postgres.GetConnectionString());
        Environment.SetEnvironmentVariable(
            "ConnectionStrings__Redis", "127.0.0.1:6399");

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");

                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IHostedService>();
                    services.RemoveAll<ICacheService>();
                    services.RemoveAll<IClickEventPublisher>();
                    services.AddSingleton<ICacheService, NoOpCacheService>();
                    services.AddSingleton<IClickEventPublisher, NoOpClickEventPublisher>();
                });
            });

        _factory.UseKestrel(0);
        _factory.StartServer();

        var address = _factory.Services
            .GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.First();

        _client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(address)
        };
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();

        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", null);
        Environment.SetEnvironmentVariable("ConnectionStrings__Redis", null);
    }

    [Fact]
    public async Task Shorten_And_Redirect_UnicodeUrl_Should_Return_302_With_Ascii_Location()
    {
        var shortenResponse = await _client.PostAsJsonAsync(
            "/api/urls",
            new ShortenUrlRequest("https://örnek.com/yol?q=türkçe&emoji=🚀"));

        Assert.Equal(HttpStatusCode.Created, shortenResponse.StatusCode);

        using var payload = await JsonDocument.ParseAsync(await shortenResponse.Content.ReadAsStreamAsync());
        string shortCode = payload.RootElement.GetProperty("shortCode").GetString()!;

        var redirectResponse = await _client.GetAsync($"/{shortCode}");

        Assert.Equal(HttpStatusCode.Redirect, redirectResponse.StatusCode);
        Assert.NotNull(redirectResponse.Headers.Location);
        Assert.Equal(
            "https://xn--rnek-4qa.com/yol?q=t%C3%BCrk%C3%A7e&emoji=%F0%9F%9A%80",
            redirectResponse.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Redirect_LegacyNonAsciiRecordInDatabase_Should_Return_422_Instead_Of_500()
    {
        const long legacyId = 9_000_000_000_001;
        string shortCode = Base62Encoder.Encode(legacyId);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            await db.Database.ExecuteSqlAsync(
                $@"INSERT INTO short_urls (id, original_url, short_code, created_at_utc)
               VALUES ({legacyId}, {"https://örnek.com/test"}, {shortCode}, now())");
        }

        var response = await _client.GetAsync($"/{shortCode}");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    private sealed class NoOpCacheService : ICacheService
    {
        public Task<string?> GetStringAsync(string key, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>(null);

        public Task SetStringAsync(string key, string value, TimeSpan expiry, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class NoOpClickEventPublisher : IClickEventPublisher
    {
        public ValueTask PublishAsync(ClickEventMessage message, CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;
    }
}
