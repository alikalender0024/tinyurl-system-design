using TinyUrl.Domain.Entities;

namespace TinyUrl.Application.Abstractions;

public interface IClickEventRepository
{
    Task AddAsync(ClickEvent clickEvent, CancellationToken cancellationToken = default);
}