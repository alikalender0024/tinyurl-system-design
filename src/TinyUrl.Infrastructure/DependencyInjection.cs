using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TinyUrl.Application.Abstractions;
using TinyUrl.Infrastructure.Persistence;
using TinyUrl.Infrastructure.Repositories;

namespace TinyUrl.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string connectionString)
    {
        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddScoped<IShortUrlRepository, ShortUrlRepository>();

        return services;
    }
}