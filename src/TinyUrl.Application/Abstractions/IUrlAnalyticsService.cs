using TinyUrl.Application.DTOs;

namespace TinyUrl.Application.Abstractions;

public interface IUrlAnalyticsService
{
    Task<UrlAnalyticsQueryResult> GetAnalyticsAsync(
        Guid userId,
        string shortCode,
        CancellationToken cancellationToken = default);
}

public enum UrlAnalyticsStatus
{
    Success,
    NotFound,
    Forbidden
}

public sealed record UrlAnalyticsQueryResult(
    UrlAnalyticsStatus Status,
    UrlAnalyticsResponse? Data = null);