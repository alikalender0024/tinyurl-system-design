using Microsoft.EntityFrameworkCore;
using TinyUrl.Application.Abstractions;
using TinyUrl.Domain.Entities;
using TinyUrl.Infrastructure.Persistence;

namespace TinyUrl.Infrastructure.Repositories;

public sealed class ShortUrlRepository(AppDbContext dbContext) : IShortUrlRepository
{
    public async Task<ShortUrl?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
    {
        // Yönlendirme (GET /{code}) salt-okunur (read-only) bir işlemdir.
        // AsNoTracking() kullanarak EF Core Change Tracker'ın bellek kopyası (snapshot) almasını engelliyoruz.
        return await dbContext.ShortUrls
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task AddAsync(ShortUrl shortUrl, CancellationToken cancellationToken = default)
    {
        await dbContext.ShortUrls.AddAsync(shortUrl, cancellationToken);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}