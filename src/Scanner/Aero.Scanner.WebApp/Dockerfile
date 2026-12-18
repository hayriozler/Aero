# syntax=docker/dockerfile:1
# Build context is the repository root:  docker build -f src/Scanner/Aero.Scanner.WebApp/Dockerfile .
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS base
WORKDIR /app
# The log folder (/app/logs) and the data protection key folder belong to the app user; a new named volume mounted on either copies that ownership.
RUN mkdir -p /app/logs /home/app/.aspnet && chown $APP_UID:0 /app/logs /home/app/.aspnet
USER $APP_UID
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG BUILD_CONFIGURATION=Release
# The project builds its CSS with Tailwind (npm ci + node) during the build.
RUN apt-get update && apt-get install -y --no-install-recommends nodejs npm && rm -rf /var/lib/apt/lists/*
WORKDIR /src
COPY . .
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet publish "src/Scanner/Aero.Scanner.WebApp/Aero.Scanner.WebApp.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Aero.Scanner.WebApp.dll"]
