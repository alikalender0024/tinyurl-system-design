using Microsoft.AspNetCore.Mvc;
using TinyUrl.Application.Abstractions;

namespace TinyUrl.Api.Controllers;

[ApiController]
public sealed class RedirectController(IUrlShortenerService urlShortenerService) : ControllerBase
{
    [HttpGet("/{shortCode:minlength(1):maxlength(11)}")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RedirectToOriginal(
        [FromRoute] string shortCode,
        CancellationToken cancellationToken)
    {
        var originalUrl = await urlShortenerService.ResolveOriginalUrlAsync(shortCode, cancellationToken);

        if (originalUrl is null)
            return NotFound();

        // Redirect() ASP.NET Core'da HTTP 302 Found döndürür (RedirectPermanent 301 döndürür).
        return Redirect(originalUrl);
    }
}