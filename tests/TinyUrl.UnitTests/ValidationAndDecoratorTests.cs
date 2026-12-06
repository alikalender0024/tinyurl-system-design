using Microsoft.Extensions.Logging.Abstractions;
using TinyUrl.Application.Abstractions;
using TinyUrl.Application.Decorators;
using TinyUrl.Application.DTOs;
using TinyUrl.Application.Validators;

namespace TinyUrl.UnitTests;

public sealed class ValidationAndDecoratorTests
{
    [Theory]
    [InlineData("")]
    [InlineData("ftp://example.com/file")]
    [InlineData("javascript:alert(1)")]
    public async Task ShortenUrlRequestValidator_Should_Fail_For_Invalid_Urls(string url)
    {
        var validator = new ShortenUrlRequestValidator();
        var result = await validator.ValidateAsync(new ShortenUrlRequest(url));

        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task RegisterRequestValidator_Should_Fail_When_Password_Is_Too_Short()
    {
        var validator = new RegisterRequestValidator();
        var result = await validator.ValidateAsync(new RegisterRequest("user@example.com", "1234567"));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RegisterRequest.Password));
    }

    [Fact]
    public async Task LoggingUrlShortenerDecorator_Should_Delegate_To_Inner_Service()
    {
        var stubService = new StubUrlShortenerService();
        var decorator = new LoggingUrlShortenerDecorator(
            stubService,
            NullLogger<LoggingUrlShortenerDecorator>.Instance);

        var resolved = await decorator.ResolveOriginalUrlAsync("4c92");

        Assert.Equal("https://example.com", resolved);
        Assert.Equal(1, stubService.ResolveCallCount);
    }

    private sealed class StubUrlShortenerService : IUrlShortenerService
    {
        public int ResolveCallCount { get; private set; }

        public Task<ShortenUrlResponse> ShortenAsync(ShortenUrlRequest request, Guid? userId = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new ShortenUrlResponse("4c92", request.OriginalUrl, DateTime.UtcNow));

        public Task<string?> ResolveOriginalUrlAsync(string shortCode, CancellationToken cancellationToken = default)
        {
            ResolveCallCount++;
            return Task.FromResult<string?>("https://example.com");
        }

        public Task<IReadOnlyList<ShortenUrlResponse>> GetUserUrlsAsync(Guid userId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ShortenUrlResponse>>([]);

        public Task<DeleteUrlResult> DeleteUserUrlAsync(Guid userId, string shortCode, CancellationToken cancellationToken = default)
            => Task.FromResult(DeleteUrlResult.Deleted);
    }
}