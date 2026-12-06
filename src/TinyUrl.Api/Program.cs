using Microsoft.AspNetCore.Diagnostics;
using TinyUrl.Application;
using TinyUrl.Domain.Exceptions;
using TinyUrl.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
                       ?? throw new InvalidOperationException("Connection string 'DefaultConnection' bulunamadı.");

// Katman bağımlılıklarını kaydet
builder.Services.AddApplication();
builder.Services.AddInfrastructure(connectionString);

builder.Services.AddControllers();
builder.Services.AddProblemDetails();

var app = builder.Build();

// v1 için hafif hata yakalama (v2'de kapsamlı GlobalExceptionMiddleware ile genişletilecek)
app.UseExceptionHandler(exceptionApp =>
{
    exceptionApp.Run(async context =>
    {
        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;

        if (exception is DomainException domainException)
        {
            await Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "İş Kuralı İhlali",
                    detail: domainException.Message)
                .ExecuteAsync(context);
            return;
        }

        await Results.Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Beklenmeyen Sunucu Hatası")
            .ExecuteAsync(context);
    });
});

app.MapGet("/health", () => Results.Ok(new { status = "healthy", timestampUtc = DateTime.UtcNow }));
app.MapControllers();

app.Run();