using TinyUrl.Application.DTOs;

namespace TinyUrl.Application.Abstractions;

public interface IUrlShortenerService
{
    Task<ShortenUrlResponse> ShortenAsync(ShortenUrlRequest request, CancellationToken cancellationToken = default);
    Task<string?> ResolveOriginalUrlAsync(string shortCode, CancellationToken cancellationToken = default);
}