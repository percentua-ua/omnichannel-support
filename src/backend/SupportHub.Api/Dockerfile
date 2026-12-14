# syntax=docker/dockerfile:1
# Build from repo root:
#   docker build -f src/backend/SupportHub.Api/Dockerfile -t supporthub-api .
# The image serves the admin UI from wwwroot, like `dotnet run` after `npm run build`.
#
# Layer order is for caching: package manifests are copied and restored before the sources, so a code change
# reuses the restored npm/NuGet layers. The ui and build stages run in parallel.

FROM node:22-alpine AS ui
WORKDIR /web
COPY src/frontend/package.json src/frontend/package-lock.json ./
RUN --mount=type=cache,target=/root/.npm \
    npm ci --prefer-offline --no-audit --no-fund
COPY src/frontend/ ./
RUN npx vite build --outDir /out --emptyOutDir

# Same SDK as global.json, so the image builds with the analyzers CI and developers use.
FROM mcr.microsoft.com/dotnet/sdk:10.0.400 AS build
WORKDIR /src

# 1. Restore: only what NuGet needs. Changes here are rare, so this layer is usually cached.
COPY nuget.config Directory.Build.props Directory.Packages.props global.json .editorconfig ./
# --parents keeps each project's folder, so a new project under src/backend needs no Dockerfile change.
COPY --parents src/backend/*/*.csproj ./
RUN dotnet restore src/backend/SupportHub.Api/SupportHub.Api.csproj

# 2. Build: the sources (bin/obj are left out by .dockerignore).
COPY src/backend/ src/backend/

# Analyzers are enforced by `dotnet build` (CI's .NET job, developers); skipping them here only saves time.
RUN dotnet publish src/backend/SupportHub.Api/SupportHub.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:RunAnalyzers=false \
    /p:OpenApiGenerateDocuments=false \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
COPY --from=ui /out ./wwwroot
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "SupportHub.Api.dll"]
