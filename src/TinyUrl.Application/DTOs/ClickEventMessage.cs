namespace TinyUrl.Application.DTOs;

public sealed record ClickEventMessage(
    string ShortCode,
    DateTime ClickedAtUtc,
    string? UserAgent,
    string? IpAddress,
    string? Referer);