FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY ["src/TinyUrl.Domain/TinyUrl.Domain.csproj", "src/TinyUrl.Domain/"]
COPY ["src/TinyUrl.Application/TinyUrl.Application.csproj", "src/TinyUrl.Application/"]
COPY ["src/TinyUrl.Infrastructure/TinyUrl.Infrastructure.csproj", "src/TinyUrl.Infrastructure/"]
COPY ["src/TinyUrl.Api/TinyUrl.Api.csproj", "src/TinyUrl.Api/"]

RUN dotnet restore "src/TinyUrl.Api/TinyUrl.Api.csproj"

COPY src/ src/
RUN dotnet publish "src/TinyUrl.Api/TinyUrl.Api.csproj" \
    -c Release \
    -o /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app

USER $APP_UID
EXPOSE 8080

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "TinyUrl.Api.dll"]
