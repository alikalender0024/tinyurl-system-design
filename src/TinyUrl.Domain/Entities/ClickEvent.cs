namespace TinyUrl.Domain.Entities;

public sealed class ClickEvent
{
    public const int MaxShortCodeLength = 11;
    public const int MaxUserAgentLength = 512;
    public const int MaxIpAddressLength = 45;
    public const int MaxRefererLength = 2048;

    public Guid Id { get; private set; }
    public string ShortCode { get; private set; } = string.Empty;
    public DateTime ClickedAtUtc { get; private set; }
    public string? UserAgent { get; private set; }
    public string? IpAddress { get; private set; }
    public string? Referer { get; private set; }

    private ClickEvent() { }

    public static ClickEvent Create(
        string shortCode,
        DateTime clickedAtUtc,
        string? userAgent,
        string? ipAddress,
        string? referer)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(shortCode);

        return new ClickEvent
        {
            Id = Guid.CreateVersion7(),
            ShortCode = Truncate(shortCode.Trim(), MaxShortCodeLength)!,
            ClickedAtUtc = clickedAtUtc.Kind == DateTimeKind.Utc
                ? clickedAtUtc
                : DateTime.SpecifyKind(clickedAtUtc, DateTimeKind.Utc),
            UserAgent = Truncate(userAgent, MaxUserAgentLength),
            IpAddress = Truncate(ipAddress, MaxIpAddressLength),
            Referer = Truncate(referer, MaxRefererLength)
        };
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}