using TinyUrl.Domain.Entities;

namespace TinyUrl.Application.Abstractions;

public interface IShortUrlRepository
{
    Task<long> GetNextIdAsync(CancellationToken cancellationToken = default);
    Task<ShortUrl?> GetByIdAsync(long id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ShortUrl>> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task AddAsync(ShortUrl shortUrl, CancellationToken cancellationToken = default);
    void Remove(ShortUrl shortUrl);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}