# Build from repo root:
#   docker build -f src/backend/SupportHub.Api/Dockerfile -t supporthub-api .
# The image serves the admin UI from wwwroot, like `dotnet run` after `npm run build`.

FROM node:22-alpine AS ui
WORKDIR /web
COPY src/frontend/package.json src/frontend/package-lock.json ./
RUN npm ci
COPY src/frontend/ ./
RUN npx vite build --outDir /out --emptyOutDir

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# .editorconfig carries the analyzer severities; without it the Release build fails on rules the repo turns off.
COPY nuget.config Directory.Build.props Directory.Packages.props SupportHub.slnx .editorconfig ./
COPY src/backend/SupportHub.Common/ src/backend/SupportHub.Common/
COPY src/backend/SupportHub.DataLayer/ src/backend/SupportHub.DataLayer/
COPY src/backend/SupportHub.Core/ src/backend/SupportHub.Core/
COPY src/backend/SupportHub.Integrations/ src/backend/SupportHub.Integrations/
COPY src/backend/SupportHub.Auth/ src/backend/SupportHub.Auth/
COPY src/backend/SupportHub.Api/ src/backend/SupportHub.Api/

RUN dotnet publish src/backend/SupportHub.Api/SupportHub.Api.csproj \
    -c Release \
    -o /app/publish \
    /p:OpenApiGenerateDocuments=false \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
COPY --from=ui /out ./wwwroot
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "SupportHub.Api.dll"]
