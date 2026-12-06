using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TinyUrl.Application.Abstractions;
using TinyUrl.Application.DTOs;
using TinyUrl.Domain.Entities;

namespace TinyUrl.Infrastructure.Messaging;

public sealed class ClickEventConsumerWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqSettings> options,
    ILogger<ClickEventConsumerWorker> logger) : BackgroundService
{
    private const int BatchSize = 100;
    private const ushort PrefetchCount = 200;
    private const int MaxDbRetries = 3;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(500);

    private sealed record PendingDelivery(ulong DeliveryTag, ClickEvent Entity);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = options.Value.HostName,
            Port = options.Value.Port,
            UserName = options.Value.UserName,
            Password = options.Value.Password
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try { await ConsumeBatchesAsync(factory, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "RabbitMQ baglantisi kesildi; 3 sn sonra yeniden denenecek.");
                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
            }
        }
    }

    private async Task ConsumeBatchesAsync(ConnectionFactory factory, CancellationToken stoppingToken)
    {
        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        var queueName = options.Value.QueueName;

        await ClickEventQueueTopology.DeclareAsync(channel, queueName, stoppingToken);
        await channel.BasicQosAsync(0, PrefetchCount, false, stoppingToken);

        var buffer = Channel.CreateBounded<PendingDelivery>(new BoundedChannelOptions(PrefetchCount)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait
        });

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            try
            {
                var msg = JsonSerializer.Deserialize<ClickEventMessage>(ea.Body.Span);
                if (msg is null || string.IsNullOrWhiteSpace(msg.ShortCode))
                {
                    await channel.BasicNackAsync(ea.DeliveryTag, false, false, stoppingToken);
                    return;
                }
                var entity = ClickEvent.Create(msg.ShortCode, msg.ClickedAtUtc, msg.UserAgent, msg.IpAddress, msg.Referer);
                await buffer.Writer.WriteAsync(new PendingDelivery(ea.DeliveryTag, entity), stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Gecersiz mesaj DLQ kuyruguna yonlendirildi. Tag={Tag}", ea.DeliveryTag);
                await channel.BasicNackAsync(ea.DeliveryTag, false, false, stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(queueName, autoAck: false, consumer: consumer, cancellationToken: stoppingToken);
        await ReadAndFlushLoopAsync(channel, buffer.Reader, stoppingToken);
    }

    private async Task ReadAndFlushLoopAsync(IChannel channel, ChannelReader<PendingDelivery> reader, CancellationToken stoppingToken)
    {
        var batch = new List<PendingDelivery>(BatchSize);
        while (!stoppingToken.IsCancellationRequested && await reader.WaitToReadAsync(stoppingToken))
        {
            batch.Clear();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            timeoutCts.CancelAfter(FlushInterval);
            try
            {
                while (batch.Count < BatchSize)
                {
                    if (reader.TryRead(out var item)) { batch.Add(item); continue; }
                    if (!await reader.WaitToReadAsync(timeoutCts.Token)) break;
                }
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested) { }

            if (batch.Count > 0) await FlushBatchAsync(channel, batch, stoppingToken);
        }
    }

    private async Task FlushBatchAsync(IChannel channel, List<PendingDelivery> batch, CancellationToken stoppingToken)
    {
        ulong maxTag = batch.Max(x => x.DeliveryTag);
        for (int attempt = 1; attempt <= MaxDbRetries; attempt++)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var repo = scope.ServiceProvider.GetRequiredService<IClickEventRepository>();
                await repo.AddRangeAsync(batch.Select(x => x.Entity), stoppingToken);
                await channel.BasicAckAsync(maxTag, multiple: true, cancellationToken: stoppingToken);
                logger.LogInformation("Toplu tiklama kaydi tamamlandi. Adet={Count}, MaxTag={MaxTag}", batch.Count, maxTag);
                return;
            }
            catch (Exception ex) when (attempt < MaxDbRetries && !stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Toplu yazim basarisiz (Deneme {Attempt}/{Max}).", attempt, MaxDbRetries);
                await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Tum denemeler basarisiz; {Count} mesaj DLQ kuyruguna gonderiliyor.", batch.Count);
                await channel.BasicNackAsync(maxTag, multiple: true, requeue: false, cancellationToken: stoppingToken);
            }
        }
    }
}
