using TinyUrl.Application.DTOs;

namespace TinyUrl.Application.Abstractions;

public enum DeleteUrlResult
{
    Deleted,
    NotFound,
    Forbidden
}

public interface IUrlShortenerService
{
    Task<ShortenUrlResponse> ShortenAsync(
        ShortenUrlRequest request,
        Guid? userId = null,
        CancellationToken cancellationToken = default);

    Task<string?> ResolveOriginalUrlAsync(
        string shortCode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ShortenUrlResponse>> GetUserUrlsAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<DeleteUrlResult> DeleteUserUrlAsync(
        Guid userId,
        string shortCode,
        CancellationToken cancellationToken = default);
}