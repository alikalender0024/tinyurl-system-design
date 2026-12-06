using TinyUrl.Infrastructure.Security;

namespace TinyUrl.UnitTests;

public sealed class Pbkdf2PasswordHasherTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new();

    [Fact]
    public void Hash_And_Verify_Should_Succeed_For_Correct_Password()
    {
        string hash = _hasher.Hash("StrongPass123!");

        Assert.True(_hasher.Verify("StrongPass123!", hash));
        Assert.False(_hasher.Verify("WrongPass123!", hash));
    }

    [Fact]
    public void Hash_Should_Generate_Different_Salts_For_Same_Password()
    {
        string hash1 = _hasher.Hash("SamePassword!");
        string hash2 = _hasher.Hash("SamePassword!");

        Assert.NotEqual(hash1, hash2);
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid-format")]
    [InlineData("1000.notbase64.notbase64")]
    public void Verify_Should_Return_False_For_Malformed_Stored_Hash(string malformedHash)
    {
        Assert.False(_hasher.Verify("AnyPassword", malformedHash));
    }
}