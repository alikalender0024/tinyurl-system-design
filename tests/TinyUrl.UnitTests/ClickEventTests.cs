using TinyUrl.Domain.Entities;

namespace TinyUrl.UnitTests;

public sealed class ClickEventTests
{
    [Fact]
    public void Create_Should_Generate_UuidV7_And_Preserve_Valid_Metadata()
    {
        var now = DateTime.UtcNow;

        var clickEvent = ClickEvent.Create(
            "4c92",
            now,
            "Mozilla/5.0",
            "127.0.0.1",
            "https://example.com");

        Assert.NotEqual(Guid.Empty, clickEvent.Id);
        Assert.Equal(7, clickEvent.Id.Version);
        Assert.Equal("4c92", clickEvent.ShortCode);
        Assert.Equal("Mozilla/5.0", clickEvent.UserAgent);
        Assert.Equal("127.0.0.1", clickEvent.IpAddress);
        Assert.Equal("https://example.com", clickEvent.Referer);
    }

    [Fact]
    public void Create_Should_Truncate_Oversized_UserAgent_And_Normalize_Blank_Values()
    {
        string oversizedUserAgent = new('A', 1000);

        var clickEvent = ClickEvent.Create(
            "4c92",
            DateTime.UtcNow,
            oversizedUserAgent,
            "   ",
            null);

        Assert.Equal(ClickEvent.MaxUserAgentLength, clickEvent.UserAgent!.Length);
        Assert.Null(clickEvent.IpAddress);
        Assert.Null(clickEvent.Referer);
    }
}