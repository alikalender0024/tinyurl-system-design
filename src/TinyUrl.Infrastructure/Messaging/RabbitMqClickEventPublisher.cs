using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using TinyUrl.Application.Abstractions.Messaging;
using TinyUrl.Application.DTOs;

namespace TinyUrl.Infrastructure.Messaging;

public sealed class RabbitMqClickEventPublisher(
    IOptions<RabbitMqSettings> options,
    ILogger<RabbitMqClickEventPublisher> logger) : IClickEventPublisher, IAsyncDisposable
{
    private readonly RabbitMqSettings _settings = options.Value;
    private readonly SemaphoreSlim _channelLock = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    public async ValueTask PublishAsync(ClickEventMessage message, CancellationToken cancellationToken = default)
    {
        try
        {
            await _channelLock.WaitAsync(cancellationToken);
            try
            {
                var channel = await EnsureChannelAsync(cancellationToken);
                byte[] body = JsonSerializer.SerializeToUtf8Bytes(message);

                var properties = new BasicProperties
                {
                    Persistent = true,
                    ContentType = "application/json"
                };

                await channel.BasicPublishAsync(
                    exchange: string.Empty,
                    routingKey: _settings.QueueName,
                    mandatory: false,
                    basicProperties: properties,
                    body: body,
                    cancellationToken: cancellationToken);
            }
            finally
            {
                _channelLock.Release();
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "ClickEvent kuyruğa gönderilemedi (Fail-Open aktif). ShortCode: {ShortCode}", message.ShortCode);
            await ResetConnectionAsync();
        }
    }

    private async Task<IChannel> EnsureChannelAsync(CancellationToken cancellationToken)
    {
        if (_connection is { IsOpen: true } && _channel is { IsOpen: true })
            return _channel;

        await ResetConnectionAsync();

        var factory = new ConnectionFactory
        {
            HostName = _settings.HostName,
            Port = _settings.Port,
            UserName = _settings.UserName,
            Password = _settings.Password
        };

        _connection = await factory.CreateConnectionAsync(cancellationToken);
        _channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await _channel.QueueDeclareAsync(
            queue: _settings.QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);

        return _channel;
    }

    private async Task ResetConnectionAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
            _channel = null;
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await ResetConnectionAsync();
        _channelLock.Dispose();
    }
}
