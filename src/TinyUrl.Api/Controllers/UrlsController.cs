using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TinyUrl.Api.Extensions;
using TinyUrl.Application.Abstractions;
using TinyUrl.Application.DTOs;

namespace TinyUrl.Api.Controllers;

[ApiController]
[Route("api/urls")]
public sealed class UrlsController(
    IUrlShortenerService urlShortenerService,
    IUrlAnalyticsService urlAnalyticsService) : ControllerBase
{
    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.WritePolicy)]
    [ProducesResponseType(typeof(ShortenUrlApiResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Shorten(
        [FromBody] ShortenUrlRequest request,
        CancellationToken cancellationToken)
    {
        Guid? userId = TryGetCurrentUserId();

        var result = await urlShortenerService.ShortenAsync(request, userId, cancellationToken);

        var shortUrl = $"{Request.Scheme}://{Request.Host}/{result.ShortCode}";
        var response = new ShortenUrlApiResponse(
            result.ShortCode,
            shortUrl,
            result.OriginalUrl,
            result.CreatedAtUtc);

        return Created(shortUrl, response);
    }

    [HttpGet("my")]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<ShortenUrlApiResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyUrls(CancellationToken cancellationToken)
    {
        var userId = GetRequiredUserId();
        var urls = await urlShortenerService.GetUserUrlsAsync(userId, cancellationToken);

        var response = urls
            .Select(x => new ShortenUrlApiResponse(
                x.ShortCode,
                $"{Request.Scheme}://{Request.Host}/{x.ShortCode}",
                x.OriginalUrl,
                x.CreatedAtUtc))
            .ToList();

        return Ok(response);
    }

    [HttpGet("{shortCode:minlength(1):maxlength(11)}/analytics")]
    [Authorize]
    [ProducesResponseType(typeof(UrlAnalyticsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUrlAnalytics(
        [FromRoute] string shortCode,
        CancellationToken cancellationToken)
    {
        var userId = GetRequiredUserId();
        var result = await urlAnalyticsService.GetAnalyticsAsync(userId, shortCode, cancellationToken);

        return result.Status switch
        {
            UrlAnalyticsStatus.Success => Ok(result.Data),
            UrlAnalyticsStatus.Forbidden => Forbid(),
            _ => NotFound()
        };
    }

    [HttpDelete("{shortCode:minlength(1):maxlength(11)}")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteMyUrl(
        [FromRoute] string shortCode,
        CancellationToken cancellationToken)
    {
        var userId = GetRequiredUserId();
        var result = await urlShortenerService.DeleteUserUrlAsync(userId, shortCode, cancellationToken);

        return result switch
        {
            DeleteUrlResult.Deleted => NoContent(),
            DeleteUrlResult.Forbidden => Forbid(),
            _ => NotFound()
        };
    }

    private Guid? TryGetCurrentUserId()
    {
        var subClaim = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return Guid.TryParse(subClaim, out var userId) ? userId : null;
    }

    private Guid GetRequiredUserId()
        => TryGetCurrentUserId() ?? throw new UnauthorizedAccessException("Geçersiz kullanıcı kimliği.");
}

public sealed record ShortenUrlApiResponse(
    string ShortCode,
    string ShortUrl,
    string OriginalUrl,
    DateTime CreatedAtUtc);