using TinyUrl.Application.DTOs;

namespace TinyUrl.Application.Abstractions.Messaging;

public interface IClickEventPublisher
{
    ValueTask PublishAsync(ClickEventMessage message, CancellationToken cancellationToken = default);
}
