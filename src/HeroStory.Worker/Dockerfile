# syntax=docker/dockerfile:1.7
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/HeroStory.Core/HeroStory.Core.csproj", "HeroStory.Core/"]
COPY ["src/HeroStory.Infrastructure/HeroStory.Infrastructure.csproj", "HeroStory.Infrastructure/"]
COPY ["src/HeroStory.Api/HeroStory.Api.csproj", "HeroStory.Api/"]
COPY ["src/HeroStory.Worker/HeroStory.Worker.csproj", "HeroStory.Worker/"]
RUN dotnet restore "HeroStory.Worker/HeroStory.Worker.csproj"

COPY ["src/HeroStory.Core/", "HeroStory.Core/"]
COPY ["src/HeroStory.Infrastructure/", "HeroStory.Infrastructure/"]
COPY ["src/HeroStory.Api/", "HeroStory.Api/"]
COPY ["src/HeroStory.Worker/", "HeroStory.Worker/"]
RUN --mount=type=secret,id=sixlabors_license_key \
    export SixLaborsLicenseKey="$(cat /run/secrets/sixlabors_license_key 2>/dev/null || true)" && \
    dotnet publish "HeroStory.Worker/HeroStory.Worker.csproj" \
      --configuration Release \
      --no-restore \
      --output /app/publish \
      /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_ENVIRONMENT=Production \
    ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "HeroStory.Worker.dll"]
