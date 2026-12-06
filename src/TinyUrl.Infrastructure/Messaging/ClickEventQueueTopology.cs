using RabbitMQ.Client;

namespace TinyUrl.Infrastructure.Messaging;

internal static class ClickEventQueueTopology
{
    public const string DlxName = "tinyurl.click-events.dlx";
    public const string DlqName = "tinyurl.click-events.dlq";
    public const string DlqRoutingKey = "tinyurl.click-events.dead";

    public static async Task DeclareAsync(IChannel ch, string queueName, CancellationToken ct = default)
    {
        await ch.ExchangeDeclareAsync(DlxName, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: ct);
        await ch.QueueDeclareAsync(DlqName, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await ch.QueueBindAsync(DlqName, DlxName, DlqRoutingKey, cancellationToken: ct);
        var args = new Dictionary<string, object?> { ["x-dead-letter-exchange"] = DlxName, ["x-dead-letter-routing-key"] = DlqRoutingKey };
        await ch.QueueDeclareAsync(queueName, durable: true, exclusive: false, autoDelete: false, arguments: args, cancellationToken: ct);
    }
}
