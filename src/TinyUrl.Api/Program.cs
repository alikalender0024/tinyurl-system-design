using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.IdentityModel.Tokens;
using TinyUrl.Application;
using TinyUrl.Domain.Exceptions;
using TinyUrl.Infrastructure;
using TinyUrl.Infrastructure.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

var jwtSettings = builder.Configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>()
    ?? throw new InvalidOperationException("Jwt yapılandırması bulunamadı.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // .NET'in 'sub' claim'ini eski XML ClaimTypes.NameIdentifier URI'sine dönüştürmesini engeller
        options.MapInboundClaims = false;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtSettings.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SecretKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(15)
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddControllers();
builder.Services.AddProblemDetails();

var app = builder.Build();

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

        if (exception is AuthenticationDomainException authException)
        {
            await Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Kimlik Doğrulama Hatası",
                detail: authException.Message)
                .ExecuteAsync(context);
            return;
        }

        await Results.Problem(
            statusCode: StatusCodes.Status500InternalServerError,
            title: "Beklenmeyen Sunucu Hatası")
            .ExecuteAsync(context);
    });
});

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "healthy", timestampUtc = DateTime.UtcNow }));
app.MapControllers();

app.Run();