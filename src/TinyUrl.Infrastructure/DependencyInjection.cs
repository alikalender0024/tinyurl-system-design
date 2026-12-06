using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using TinyUrl.Application.Abstractions;
using TinyUrl.Application.Abstractions.Caching;
using TinyUrl.Application.Abstractions.Security;
using TinyUrl.Infrastructure.Caching;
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

        // abortConnect=false: Redis geçici olarak kapalı olsa bile uygulamanın çökmeden başlamasını sağlar
        var redisOptions = ConfigurationOptions.Parse(redisConnectionString);
        redisOptions.AbortOnConnectFail = false;
        redisOptions.ConnectTimeout = 200; // 200ms içinde bağlanamazsa vazgeç
        redisOptions.SyncTimeout = 200;
        redisOptions.AsyncTimeout = 200;   // 5000ms yerine 200ms komut zaman aşımı

        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisOptions));
        services.AddSingleton<ICacheService, RedisCacheService>();

        services.Configure<JwtSettings>(configuration.GetSection(JwtSettings.SectionName));

        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();

        services.AddScoped<IShortUrlRepository, ShortUrlRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();

        return services;
    }
}