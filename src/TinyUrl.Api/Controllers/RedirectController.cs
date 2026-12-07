using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TinyUrl.Api.Extensions;
using TinyUrl.Application.Abstractions;
using TinyUrl.Application.Abstractions.Messaging;
using TinyUrl.Application.DTOs;
using TinyUrl.Domain.Entities;

namespace TinyUrl.Api.Controllers;

[ApiController]
[EnableRateLimiting(RateLimitingExtensions.RedirectPolicy)]
public sealed class RedirectController(
    IUrlShortenerService urlShortenerService,
    IClickEventPublisher clickEventPublisher,
    ILogger<RedirectController> logger) : ControllerBase
{
    [HttpGet("/{shortCode:minlength(1):maxlength(11)}")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RedirectToOriginal(
        [FromRoute] string shortCode,
        CancellationToken cancellationToken)
    {
        var originalUrl = await urlShortenerService.ResolveOriginalUrlAsync(shortCode, cancellationToken);

        if (originalUrl is null)
            return NotFound();

        if (!ShortUrl.IsValidAsciiRedirectTarget(originalUrl))
        {
            logger.LogWarning(
                "Yönlendirme hedefi geçerli ASCII HTTP/HTTPS URI değil (bozuk kayıt). ShortCode: {ShortCode}",
                shortCode);

            return Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "Geçersiz Yönlendirme Hedefi",
                detail: "Bu kısa bağlantının hedef adresi geçerli bir yönlendirme URI'si değil.");
        }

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