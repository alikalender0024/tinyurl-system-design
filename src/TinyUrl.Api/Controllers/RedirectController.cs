using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TinyUrl.Api.Extensions;
using TinyUrl.Application.Abstractions;
using TinyUrl.Application.Abstractions.Messaging;
using TinyUrl.Application.DTOs;

namespace TinyUrl.Api.Controllers;

[ApiController]
[EnableRateLimiting(RateLimitingExtensions.RedirectPolicy)]
public sealed class RedirectController(
    IUrlShortenerService urlShortenerService,
    IClickEventPublisher clickEventPublisher) : ControllerBase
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

        var clickEvent = new ClickEventMessage(
            ShortCode: shortCode,
            ClickedAtUtc: DateTime.UtcNow,
            UserAgent: Request.Headers.UserAgent.ToString(),
            IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
            Referer: Request.Headers.Referer.ToString());

        await clickEventPublisher.PublishAsync(clickEvent, cancellationToken);

        return Redirect(originalUrl);
    }
}