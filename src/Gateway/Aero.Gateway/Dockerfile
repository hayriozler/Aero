# See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS base
RUN mkdir -p /app/logs /home/app/.aspnet && chown $APP_UID:0 /app/logs /home/app/.aspnet
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081


# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["Directory.Packages.props", "."]
COPY ["Directory.Build.props", "."]
COPY ["src/Aspire/Aero.ServiceDefaults/Aero.ServiceDefaults.csproj", "src/Aspire/Aero.ServiceDefaults/"]
COPY ["src/Gateway/Aero.Gateway/Aero.Gateway.csproj", "src/Gateway/Aero.Gateway/"]
RUN dotnet restore "src/Gateway/Aero.Gateway/Aero.Gateway.csproj"
COPY . .
WORKDIR "/src/src/Gateway/Aero.Gateway"
RUN dotnet build "./Aero.Gateway.csproj" -c $BUILD_CONFIGURATION -o /app/build

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./Aero.Gateway.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Aero.Gateway.dll"]