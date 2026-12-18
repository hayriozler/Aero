# syntax=docker/dockerfile:1
# Build context is the repository root:  docker build -f src/TextMessageParser/Aero.TextMessageParser.Migrations/Dockerfile .
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS base
WORKDIR /app
# The log folder (/app/logs) and the data protection key folder belong to the app user; a new named volume mounted on either copies that ownership.
RUN mkdir -p /app/logs /home/app/.aspnet && chown $APP_UID:0 /app/logs /home/app/.aspnet
USER $APP_UID

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY . .
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet publish "src/TextMessageParser/Aero.TextMessageParser.Migrations/Aero.TextMessageParser.Migrations.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Aero.TextMessageParser.Migrations.dll"]
