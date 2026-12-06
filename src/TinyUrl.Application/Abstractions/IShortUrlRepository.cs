using TinyUrl.Domain.Entities;

namespace TinyUrl.Application.Abstractions;

public interface IShortUrlRepository
{
    Task<ShortUrl?> GetByIdAsync(long id, CancellationToken cancellationToken = default);
    Task AddAsync(ShortUrl shortUrl, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}