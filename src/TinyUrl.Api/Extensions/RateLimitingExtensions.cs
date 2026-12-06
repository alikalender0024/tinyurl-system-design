using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace TinyUrl.Api.Extensions;

public sealed class RateLimitingSettings
{
    public const string SectionName = "RateLimiting";

    public int RedirectTokenLimit { get; init; } = 60;
    public int RedirectTokensPerPeriod { get; init; } = 30;
    public int RedirectReplenishmentSeconds { get; init; } = 10;

    public int WritePermitLimit { get; init; } = 10;
    public int WriteWindowSeconds { get; init; } = 60;
}

public static class RateLimitingExtensions
{
    public const string RedirectPolicy = "redirect-token-bucket";
    public const string WritePolicy = "write-fixed-window";

    public static IServiceCollection AddApiRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var settings = configuration
            .GetSection(RateLimitingSettings.SectionName)
            .Get<RateLimitingSettings>() ?? new RateLimitingSettings();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // 1. Okuma / Yönlendirme Politikası: Token Bucket (Burst dostu, ortalama hız korumalı)
            options.AddPolicy(RedirectPolicy, httpContext =>
            {
                string partitionKey = ResolvePartitionKey(httpContext);

                return RateLimitPartition.GetTokenBucketLimiter(
                    partitionKey,
                    _ => new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = settings.RedirectTokenLimit,
                        TokensPerPeriod = settings.RedirectTokensPerPeriod,
                        ReplenishmentPeriod = TimeSpan.FromSeconds(settings.RedirectReplenishmentSeconds),
                        AutoReplenishment = true,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        // Kuyrukta istek bekletip Kestrel thread'lerini kilitlemek yerine anında 429 dön (Fail-Fast)
                        QueueLimit = 0
                    });
            });

            // 2. Yazma / Auth Politikası: Fixed Window (Spam ve brute-force önleyici)
            options.AddPolicy(WritePolicy, httpContext =>
            {
                string partitionKey = ResolvePartitionKey(httpContext);

                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = settings.WritePermitLimit,
                        Window = TimeSpan.FromSeconds(settings.WriteWindowSeconds),
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        QueueLimit = 0
                    });
            });

            // Limit aşıldığında RFC 7807 ProblemDetails ve Retry-After başlığı döndür
            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }

                var problemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "İstek Limiti Aşıldı",
                    Detail = "Çok fazla istek gönderdiniz. Lütfen Retry-After başlığında belirtilen süre kadar bekleyin.",
                    Instance = context.HttpContext.Request.Path
                };
                problemDetails.Extensions["correlationId"] = context.HttpContext.TraceIdentifier;

                await context.HttpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
            };
        });

        return services;
    }

    private static string ResolvePartitionKey(HttpContext context)
    {
        // Kimliği doğrulanmış kullanıcılar için UserId, anonim istekler için istemci IP adresi kullanılır.
        // Böylece tek bir kötü niyetli IP tüm sistemin kotasını tüketemez (Partitioned Rate Limiting).
        var sub = context.User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!string.IsNullOrWhiteSpace(sub))
            return $"user:{sub}";

        return $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
    }
}