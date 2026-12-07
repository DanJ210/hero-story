FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/HeroStory.Core/HeroStory.Core.csproj", "HeroStory.Core/"]
COPY ["src/HeroStory.Infrastructure/HeroStory.Infrastructure.csproj", "HeroStory.Infrastructure/"]
COPY ["src/HeroStory.Api/HeroStory.Api.csproj", "HeroStory.Api/"]
RUN dotnet restore "HeroStory.Api/HeroStory.Api.csproj"

COPY ["src/HeroStory.Core/", "HeroStory.Core/"]
COPY ["src/HeroStory.Infrastructure/", "HeroStory.Infrastructure/"]
COPY ["src/HeroStory.Api/", "HeroStory.Api/"]
RUN dotnet publish "HeroStory.Api/HeroStory.Api.csproj" \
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
ENTRYPOINT ["dotnet", "HeroStory.Api.dll"]
