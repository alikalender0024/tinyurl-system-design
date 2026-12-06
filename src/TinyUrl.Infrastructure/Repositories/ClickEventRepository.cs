using TinyUrl.Application.Abstractions;
using TinyUrl.Domain.Entities;
using TinyUrl.Infrastructure.Persistence;

namespace TinyUrl.Infrastructure.Repositories;

public sealed class ClickEventRepository(AppDbContext dbContext) : IClickEventRepository
{
    public async Task AddAsync(ClickEvent clickEvent, CancellationToken cancellationToken = default)
    {
        dbContext.ClickEvents.Add(clickEvent);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}