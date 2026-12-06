using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TinyUrl.Api.Extensions;
using TinyUrl.Application.Abstractions;

namespace TinyUrl.Api.Controllers;

[ApiController]
[EnableRateLimiting(RateLimitingExtensions.RedirectPolicy)]
public sealed class RedirectController(IUrlShortenerService urlShortenerService) : ControllerBase
{
    [HttpGet("/{shortCode:minlength(1):maxlength(11)}")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RedirectToOriginal(
        [FromRoute] string shortCode,
        CancellationToken cancellationToken)
    {
        var originalUrl = await urlShortenerService.ResolveOriginalUrlAsync(shortCode, cancellationToken);

        if (originalUrl is null)
            return NotFound();

        return Redirect(originalUrl);
    }
}