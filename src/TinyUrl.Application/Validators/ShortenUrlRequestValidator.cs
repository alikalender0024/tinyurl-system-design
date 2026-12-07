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
            .Must(BeValidHttpOrHttpsUrl)
            .WithMessage("Yalnızca geçerli HTTP veya HTTPS protokolüne sahip adresler kabul edilir.")
            .Must(FitWithinNormalizedMaxLength)
            .WithMessage($"URL uzunluğu en fazla {ShortUrl.MaxUrlLength} karakter olabilir.");
    }

    private static bool BeValidHttpOrHttpsUrl(string? url)
        => ShortUrl.TryNormalizeHttpUrl(url, out _);

    private static bool FitWithinNormalizedMaxLength(string? url)
        => !ShortUrl.TryNormalizeHttpUrl(url, out string normalized) || normalized.Length <= ShortUrl.MaxUrlLength;
}