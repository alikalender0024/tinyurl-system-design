namespace TinyUrl.Infrastructure.Messaging;

public sealed class RabbitMqSettings
{
    public const string SectionName = "RabbitMq";

    public string HostName { get; init; } = "localhost";
    public int Port { get; init; } = 5672;
    public string UserName { get; init; } = "tinyurl_user";
    public string Password { get; init; } = "tinyurl_dev_password";
    public string QueueName { get; init; } = "tinyurl.click-events";
}
