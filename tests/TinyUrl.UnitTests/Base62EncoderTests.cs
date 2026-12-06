using TinyUrl.Domain.Primitives;

namespace TinyUrl.UnitTests;

public sealed class Base62EncoderTests
{
    [Theory]
    [InlineData(0, "0")]
    [InlineData(1, "1")]
    [InlineData(61, "Z")]
    [InlineData(62, "10")]
    [InlineData(1_000_000, "4c92")]
    [InlineData(long.MaxValue, "aZl8N0y58M7")]
    public void Encode_And_Decode_Should_Be_Symmetric(long id, string expectedCode)
    {
        string encoded = Base62Encoder.Encode(id);
        long decoded = Base62Encoder.Decode(encoded);

        Assert.Equal(expectedCode, encoded);
        Assert.Equal(id, decoded);
    }

    [Fact]
    public void Encode_Should_Throw_When_Id_Is_Negative()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Base62Encoder.Encode(-1));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc!")]
    [InlineData("12 34")]
    public void Decode_Should_Throw_When_Code_Contains_Invalid_Characters(string invalidCode)
    {
        Assert.Throws<ArgumentException>(() => Base62Encoder.Decode(invalidCode));
    }
}