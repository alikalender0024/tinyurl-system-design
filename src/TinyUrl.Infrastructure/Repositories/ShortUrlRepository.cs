using Microsoft.EntityFrameworkCore;
using TinyUrl.Application.Abstractions;
using TinyUrl.Domain.Entities;
using TinyUrl.Infrastructure.Persistence;

namespace TinyUrl.Infrastructure.Repositories;

public sealed class ShortUrlRepository(AppDbContext dbContext) : IShortUrlRepository
{
    public async Task<ShortUrl?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
    {
        return await dbContext.ShortUrls
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<ShortUrl>> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return await dbContext.ShortUrls
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(ShortUrl shortUrl, CancellationToken cancellationToken = default)
    {
        await dbContext.ShortUrls.AddAsync(shortUrl, cancellationToken);
    }

    public void Remove(ShortUrl shortUrl)
    {
        dbContext.ShortUrls.Remove(shortUrl);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}