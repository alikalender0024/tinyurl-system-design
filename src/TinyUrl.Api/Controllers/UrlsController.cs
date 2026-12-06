using Microsoft.AspNetCore.Mvc;
using TinyUrl.Application.Abstractions;
using TinyUrl.Application.DTOs;

namespace TinyUrl.Api.Controllers;

[ApiController]
[Route("api/urls")]
public sealed class UrlsController(IUrlShortenerService urlShortenerService) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(ShortenUrlApiResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Shorten(
        [FromBody] ShortenUrlRequest request,
        CancellationToken cancellationToken)
    {
        var result = await urlShortenerService.ShortenAsync(request, cancellationToken);

        var shortUrl = $"{Request.Scheme}://{Request.Host}/{result.ShortCode}";
        var response = new ShortenUrlApiResponse(
            result.ShortCode,
            shortUrl,
            result.OriginalUrl,
            result.CreatedAtUtc);

        return Created(shortUrl, response);
    }
}

public sealed record ShortenUrlApiResponse(
    string ShortCode,
    string ShortUrl,
    string OriginalUrl,
    DateTime CreatedAtUtc);