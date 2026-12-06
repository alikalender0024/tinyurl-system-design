using FluentValidation;
using TinyUrl.Application.DTOs;
using TinyUrl.Domain.Entities;

namespace TinyUrl.Application.Validators;

public sealed class ShortenUrlRequestValidator : AbstractValidator<ShortenUrlRequest>
{
    public ShortenUrlRequestValidator()
    {
        RuleFor(x => x.OriginalUrl)
            .NotEmpty().WithMessage("Orijinal URL alanı boş bırakılamaz.")
            .MaximumLength(ShortUrl.MaxUrlLength)
            .WithMessage($"URL uzunluğu en fazla {ShortUrl.MaxUrlLength} karakter olabilir.")
            .Must(BeValidHttpOrHttpsUrl)
            .WithMessage("Yalnızca geçerli HTTP veya HTTPS protokolüne sahip adresler kabul edilir.");
    }

    private static bool BeValidHttpOrHttpsUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
               && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}