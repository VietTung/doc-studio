# Multi-stage single-RID (linux-x64) build for Cloudflare Containers / Fly.io / Cloud Run / Docker.
# Publishes both the .NET 10 stateless demo API and the built React SPA into wwwroot.

# 1. Build React SPA
FROM node:22-alpine AS frontend
WORKDIR /client
COPY src/document-extraction-client/package*.json ./
RUN npm ci
COPY src/document-extraction-client/ ./
ARG VITE_API_BASE_URL=/api
ENV VITE_API_BASE_URL=$VITE_API_BASE_URL
RUN npm run build

# 2. Build & publish .NET 10 API targeting linux-x64 only (trims multi-OS PdfOxide native binaries)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /app
COPY DocumentExtraction.sln ./
COPY src/DocumentExtraction.Domain/DocumentExtraction.Domain.csproj src/DocumentExtraction.Domain/
COPY src/DocumentExtraction.Regions/DocumentExtraction.Regions.csproj src/DocumentExtraction.Regions/
COPY src/DocumentExtraction.Pdf/DocumentExtraction.Pdf.csproj src/DocumentExtraction.Pdf/
COPY src/DocumentExtraction.Processing/DocumentExtraction.Processing.csproj src/DocumentExtraction.Processing/
COPY src/DocumentExtraction.Pipeline/DocumentExtraction.Pipeline.csproj src/DocumentExtraction.Pipeline/
COPY src/DocumentExtraction.Server/DocumentExtraction.Server.csproj src/DocumentExtraction.Server/
RUN dotnet restore src/DocumentExtraction.Server/DocumentExtraction.Server.csproj -r linux-x64

COPY src/DocumentExtraction.Domain/ src/DocumentExtraction.Domain/
COPY src/DocumentExtraction.Regions/ src/DocumentExtraction.Regions/
COPY src/DocumentExtraction.Pdf/ src/DocumentExtraction.Pdf/
COPY src/DocumentExtraction.Processing/ src/DocumentExtraction.Processing/
COPY src/DocumentExtraction.Pipeline/ src/DocumentExtraction.Pipeline/
COPY src/DocumentExtraction.Server/ src/DocumentExtraction.Server/
COPY --from=frontend /client/dist/ src/DocumentExtraction.Server/wwwroot/

RUN dotnet publish src/DocumentExtraction.Server/DocumentExtraction.Server.csproj \
    -c Release -r linux-x64 --self-contained false --no-restore \
    -o /out

# 3. Runtime image
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=backend /out ./

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=3s --start-period=10s --retries=3 \
  CMD curl -fsS http://localhost:8080/api/health || exit 1

ENTRYPOINT ["dotnet", "DocumentExtraction.Server.dll"]
