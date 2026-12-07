using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TinyUrl.Application.Abstractions;
using TinyUrl.Domain.Entities;
using TinyUrl.Infrastructure.Persistence;

namespace TinyUrl.Infrastructure.Repositories;

public sealed class ShortUrlRepository(AppDbContext dbContext) : IShortUrlRepository
{
    public async Task<long> GetNextIdAsync(CancellationToken cancellationToken = default)
    {
        var connection = dbContext.Database.GetDbConnection();
        bool shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
            await connection.OpenAsync(cancellationToken);

        try
        {
            await using var command = connection.CreateCommand();
            command.Transaction = dbContext.Database.CurrentTransaction?.GetDbTransaction();
            command.CommandText = "SELECT nextval(pg_get_serial_sequence('short_urls', 'id'))";

            object? result = await command.ExecuteScalarAsync(cancellationToken);
            return Convert.ToInt64(result);
        }
        finally
        {
            if (shouldClose)
                await connection.CloseAsync();
        }
    }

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