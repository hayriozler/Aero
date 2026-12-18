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
COPY ["Directory.Packages.props","."]
COPY ["Directory.Build.props","."]
COPY ["src/Fids/Aero.Fids.Web/Aero.Fids.Web.csproj","src/Fids/Aero.Fids.Web/"]
COPY ["src/Aspire/Aero.ServiceDefaults/Aero.ServiceDefaults.csproj","src/Aspire/Aero.ServiceDefaults/"]
COPY ["src/Shared/Aero.Shared.Ui/Aero.Shared.Ui.csproj","src/Shared/Aero.Shared.Ui/"]
COPY ["src/Shared/Aero.Shared.Application/Aero.Shared.Application.csproj","src/Shared/Aero.Shared.Application/"]
COPY ["src/Shared/Aero.Shared.Contracts/Aero.Shared.Contracts.csproj","src/Shared/Aero.Shared.Contracts/"]
COPY ["src/Shared/Aero.Shared.Domain/Aero.Shared.Domain.csproj","src/Shared/Aero.Shared.Domain/"]
COPY ["src/Shared/Aero.Shared.Messaging.Infrastructure/Aero.Shared.Messaging.Infrastructure.csproj","src/Shared/Aero.Shared.Messaging.Infrastructure/"]
COPY ["src/Shared/Aero.Shared.Messaging/Aero.Shared.Messaging.csproj","src/Shared/Aero.Shared.Messaging/"]
COPY ["src/Shared/Aero.Shared.Infrastructure/Aero.Shared.Infrastructure.csproj","src/Shared/Aero.Shared.Infrastructure/"]
COPY ["src/Fids/Aero.Fids.Application/Aero.Fids.Application.csproj","src/Fids/Aero.Fids.Application/"]
COPY ["src/Fids/Aero.Fids.Contracts/Aero.Fids.Contracts.csproj","src/Fids/Aero.Fids.Contracts/"]
COPY ["src/Fids/Aero.Fids.Domain/Aero.Fids.Domain.csproj","src/Fids/Aero.Fids.Domain/"]
COPY ["src/Fids/Aero.Fids.Infrastructure/Aero.Fids.Infrastructure.csproj","src/Fids/Aero.Fids.Infrastructure/"]
COPY ["src/Shared/Aero.Shared.WebUtilities/Aero.Shared.WebUtilities.csproj","src/Shared/Aero.Shared.WebUtilities/"]
COPY ["src/Flight/Aero.Flight.Contracts/Aero.Flight.Contracts.csproj","src/Flight/Aero.Flight.Contracts/"]
RUN dotnet restore "./src/Fids/Aero.Fids.Web/Aero.Fids.Web.csproj"
COPY . .
WORKDIR "/src/src/Fids/Aero.Fids.Web"
RUN dotnet build "./Aero.Fids.Web.csproj" -c $BUILD_CONFIGURATION -o /app/build

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./Aero.Fids.Web.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Aero.Fids.Web.dll"]