# Stage 1: Build React Frontend
FROM node:22-alpine AS frontend-build
WORKDIR /src/frontend
COPY frontend/package*.json ./
RUN npm install
COPY frontend/ ./
RUN npm run build

# Stage 2: Build .NET 10 Backend
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend-build
WORKDIR /src/backend
COPY backend/AutoTermo.Api/AutoTermo.Api.csproj AutoTermo.Api/
RUN dotnet restore AutoTermo.Api/AutoTermo.Api.csproj
COPY backend/AutoTermo.Api/ AutoTermo.Api/
RUN dotnet publish AutoTermo.Api/AutoTermo.Api.csproj -c Release -o /app/publish --no-restore

# Stage 3: Runtime with LibreOffice (DOCX -> PDF) and CUPS client
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update && apt-get install -y --no-install-recommends \
    libreoffice-writer \
    libreoffice-common \
    fonts-liberation \
    fonts-dejavu-core \
    cups-client \
    tzdata \
    && rm -rf /var/lib/apt/lists/*

ENV TZ=America/Sao_Paulo \
    ASPNETCORE_HTTP_PORTS=8080 \
    AUTOTERMO_DATA_DIR=/app/data

COPY --from=backend-build /app/publish ./
COPY --from=frontend-build /src/frontend/dist ./wwwroot

RUN mkdir -p /app/data

EXPOSE 8080
ENTRYPOINT ["dotnet", "AutoTermo.Api.dll"]
