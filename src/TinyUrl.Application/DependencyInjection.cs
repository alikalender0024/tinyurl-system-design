using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using TinyUrl.Application.Abstractions;
using TinyUrl.Application.Decorators;
using TinyUrl.Application.Services;

namespace TinyUrl.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);

        services.AddScoped<IUrlShortenerService, UrlShortenerService>();
        services.Decorate<IUrlShortenerService, LoggingUrlShortenerDecorator>();
        services.Decorate<IUrlShortenerService, CachingUrlShortenerDecorator>();

        services.AddScoped<IUrlAnalyticsService, UrlAnalyticsService>();
        services.AddScoped<IAuthService, AuthService>();

        return services;
    }
}