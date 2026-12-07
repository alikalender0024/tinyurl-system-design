using System.Reflection;
using TinyUrl.Domain.Entities;
using TinyUrl.Domain.Exceptions;

namespace TinyUrl.UnitTests;

public sealed class ShortUrlTests
{
    [Theory]
    [InlineData("https://github.com/donnemartin/system-design-primer")]
    [InlineData("http://example.com/test?q=1")]
    public void Create_Should_Succeed_With_Valid_Http_Or_Https_Url(string validUrl)
    {
        var shortUrl = ShortUrl.Create(validUrl);

        Assert.Equal(validUrl, shortUrl.OriginalUrl);
        Assert.Equal(string.Empty, shortUrl.ShortCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-valid-url")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://files.example.com/archive.zip")]
    public void Create_Should_Throw_DomainException_For_Invalid_Or_Unsafe_Urls(string invalidUrl)
    {
        Assert.Throws<DomainException>(() => ShortUrl.Create(invalidUrl));
    }

    [Fact]
    public void AssignShortCode_Should_Generate_Base62_Code_When_Id_Is_Set()
    {
        var shortUrl = ShortUrl.Create("https://dotnet.microsoft.com");
        typeof(ShortUrl).GetProperty(nameof(ShortUrl.Id))!
            .SetValue(shortUrl, 1_000_000L);

        shortUrl.AssignShortCode();

        Assert.Equal("4c92", shortUrl.ShortCode);
    }

    [Fact]
    public void CreateWithId_Should_Set_Id_And_ShortCode_Immediately()
    {
        var shortUrl = ShortUrl.CreateWithId(1_000_000L, "https://dotnet.microsoft.com");

        Assert.Equal(1_000_000L, shortUrl.Id);
        Assert.Equal("4c92", shortUrl.ShortCode);
    }

    [Fact]
    public void CreateWithId_Should_Normalize_Unicode_Host_And_Path_To_Ascii_AbsoluteUri()
    {
        var shortUrl = ShortUrl.CreateWithId(1_000_000L, "https://örnek.com/yol?q=türkçe&emoji=🚀");

        Assert.Equal("https://xn--rnek-4qa.com/yol?q=t%C3%BCrk%C3%A7e&emoji=%F0%9F%9A%80", shortUrl.OriginalUrl);
    }

    [Fact]
    public void Create_Should_Throw_When_Normalized_PercentEncoded_Url_Exceeds_MaxLength()
    {
        string nearLimitUnicode = "https://example.com/" + new string('ü', 1000);
        Assert.Throws<DomainException>(() => ShortUrl.Create(nearLimitUnicode));
    }
}