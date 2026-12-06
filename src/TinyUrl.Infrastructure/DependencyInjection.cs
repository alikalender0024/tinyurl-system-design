using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using TinyUrl.Application.Abstractions;
using TinyUrl.Application.Abstractions.Caching;
using TinyUrl.Application.Abstractions.Messaging;
using TinyUrl.Application.Abstractions.Security;
using TinyUrl.Infrastructure.Caching;
using TinyUrl.Infrastructure.Messaging;
using TinyUrl.Infrastructure.Persistence;
using TinyUrl.Infrastructure.Repositories;
using TinyUrl.Infrastructure.Security;

namespace TinyUrl.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' bulunamadı.");

        var redisConnectionString = configuration.GetConnectionString("Redis") ?? "localhost:6379";

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString));

        var redisOptions = ConfigurationOptions.Parse(redisConnectionString);
        redisOptions.AbortOnConnectFail = false;
        redisOptions.ConnectTimeout = 200;
        redisOptions.SyncTimeout = 200;
        redisOptions.AsyncTimeout = 200;

        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisOptions));
        services.AddSingleton<ICacheService, RedisCacheService>();

        services.Configure<RabbitMqSettings>(configuration.GetSection(RabbitMqSettings.SectionName));
        services.AddSingleton<IClickEventPublisher, RabbitMqClickEventPublisher>();
        services.AddHostedService<ClickEventConsumerWorker>();

        services.Configure<JwtSettings>(configuration.GetSection(JwtSettings.SectionName));

        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();

        services.AddScoped<IShortUrlRepository, ShortUrlRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IClickEventRepository, ClickEventRepository>();

        return services;
    }
}