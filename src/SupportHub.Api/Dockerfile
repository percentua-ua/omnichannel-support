# Build from repo root:
#   docker build -f src/SupportHub.Api/Dockerfile -t supporthub-api .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY nuget.config Directory.Build.props Directory.Packages.props SupportHub.slnx ./
COPY src/SupportHub.Core/ src/SupportHub.Core/
COPY src/SupportHub.Infrastructure/ src/SupportHub.Infrastructure/
COPY src/SupportHub.Api/ src/SupportHub.Api/

RUN dotnet publish src/SupportHub.Api/SupportHub.Api.csproj \
    -c Release \
    -o /app/publish \
    /p:OpenApiGenerateDocuments=false \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "SupportHub.Api.dll"]
