using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using TinyUrl.Domain.Exceptions;

namespace TinyUrl.Api.Middleware;

public sealed class GlobalExceptionMiddleware(
    RequestDelegate next,
    ILogger<GlobalExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (ValidationException validationException)
        {
            var errors = validationException.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

            var problemDetails = new ValidationProblemDetails(errors)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Doğrulama Hatası",
                Detail = "İstek gövdesindeki bir veya daha fazla alan geçersiz.",
                Instance = context.Request.Path
            };
            problemDetails.Extensions["correlationId"] = context.TraceIdentifier;

            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(problemDetails);
        }
        catch (DomainException domainException)
        {
            logger.LogWarning("İş kuralı ihlali: {Message}", domainException.Message);
            await WriteProblemAsync(
                context,
                StatusCodes.Status400BadRequest,
                "İş Kuralı İhlali",
                domainException.Message);
        }
        catch (AuthenticationDomainException authException)
        {
            logger.LogWarning("Kimlik doğrulama reddedildi: {Message}", authException.Message);
            await WriteProblemAsync(
                context,
                StatusCodes.Status401Unauthorized,
                "Kimlik Doğrulama Hatası",
                authException.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "İşlenmeyen sunucu hatası oluştu. Path: {Path}", context.Request.Path);
            await WriteProblemAsync(
                context,
                StatusCodes.Status500InternalServerError,
                "Sunucu Hatası",
                "İsteğiniz işlenirken beklenmeyen bir hata oluştu.");
        }
    }

    private static async Task WriteProblemAsync(
        HttpContext context,
        int statusCode,
        string title,
        string detail)
    {
        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = context.Request.Path
        };
        problemDetails.Extensions["correlationId"] = context.TraceIdentifier;

        context.Response.StatusCode = statusCode;
        await context.Response.WriteAsJsonAsync(problemDetails);
    }
}