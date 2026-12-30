# Multi-stage single-RID (linux-x64) build for Cloudflare Containers / Fly.io / Cloud Run / Docker.
# Publishes both the .NET 9 stateless demo API and the built React SPA into wwwroot.

# 1. Build React SPA
FROM node:22-alpine AS frontend
WORKDIR /client
COPY src/invoice-extraction-client/package*.json ./
RUN npm ci
COPY src/invoice-extraction-client/ ./
ARG VITE_API_BASE_URL=/api
ENV VITE_API_BASE_URL=$VITE_API_BASE_URL
RUN npm run build

# 2. Build & publish .NET 9 API targeting linux-x64 only (trims multi-OS PdfOxide native binaries)
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS backend
WORKDIR /app
COPY InvoiceExtraction.sln ./
COPY src/InvoiceExtraction.Domain/InvoiceExtraction.Domain.csproj src/InvoiceExtraction.Domain/
COPY src/InvoiceExtraction.Pdf/InvoiceExtraction.Pdf.csproj src/InvoiceExtraction.Pdf/
COPY src/InvoiceExtraction.Processing/InvoiceExtraction.Processing.csproj src/InvoiceExtraction.Processing/
COPY src/InvoiceExtraction.Server/InvoiceExtraction.Server.csproj src/InvoiceExtraction.Server/
RUN dotnet restore src/InvoiceExtraction.Server/InvoiceExtraction.Server.csproj -r linux-x64

COPY src/InvoiceExtraction.Domain/ src/InvoiceExtraction.Domain/
COPY src/InvoiceExtraction.Pdf/ src/InvoiceExtraction.Pdf/
COPY src/InvoiceExtraction.Processing/ src/InvoiceExtraction.Processing/
COPY src/InvoiceExtraction.Server/ src/InvoiceExtraction.Server/
COPY --from=frontend /client/dist/ src/InvoiceExtraction.Server/wwwroot/

RUN dotnet publish src/InvoiceExtraction.Server/InvoiceExtraction.Server.csproj \
    -c Release -r linux-x64 --self-contained false --no-restore \
    -o /out

# 3. Runtime image
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app
COPY --from=backend /out ./

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=3s --start-period=10s --retries=3 \
  CMD curl -fsS http://localhost:8080/api/health || exit 1

ENTRYPOINT ["dotnet", "InvoiceExtraction.Server.dll"]
