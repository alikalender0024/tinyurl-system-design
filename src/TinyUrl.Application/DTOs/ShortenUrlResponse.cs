namespace TinyUrl.Application.DTOs;

public sealed record ShortenUrlResponse(
    string ShortCode,
    string OriginalUrl,
    DateTime CreatedAtUtc);