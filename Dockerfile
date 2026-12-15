# syntax=docker/dockerfile:1

# Build with the SDK pinned in global.json (10.0.4xx); it compiles the net8.0 projects.
# The runtime stage below stays on ASP.NET Core 8, the framework the app targets.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first to leverage layer caching
COPY global.json Directory.Build.props ./
COPY src/PolicyService.Api/PolicyService.Api.csproj src/PolicyService.Api/
COPY src/PolicyService.Application/PolicyService.Application.csproj src/PolicyService.Application/
COPY src/PolicyService.Domain/PolicyService.Domain.csproj src/PolicyService.Domain/
COPY src/PolicyService.Infrastructure/PolicyService.Infrastructure.csproj src/PolicyService.Infrastructure/
RUN dotnet restore src/PolicyService.Api/PolicyService.Api.csproj

COPY src/ src/
RUN dotnet publish src/PolicyService.Api/PolicyService.Api.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
USER app
ENTRYPOINT ["dotnet", "PolicyService.Api.dll"]
