# Giai Ä‘oáº¡n 1: Build Frontend React + Vite -> wwwroot
FROM node:20-alpine AS frontend
WORKDIR /src/clientapp
COPY clientapp/package*.json ./
RUN npm ci --no-audit --no-fund
COPY clientapp/ ./
RUN npm run build

# Giai Ä‘oáº¡n 2: Build Backend .NET 8 tá»‘i Æ°u RAM cho Render Free (512MB)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src
COPY PersonalOpsHub.csproj ./
COPY Platform/VinaCore.Core/VinaCore.Core.csproj ./Platform/VinaCore.Core/
RUN dotnet restore PersonalOpsHub.csproj -m:1 /nr:false /p:UseSharedCompilation=false
COPY . ./
COPY --from=frontend /src/wwwroot ./wwwroot
RUN dotnet publish PersonalOpsHub.csproj -c Release -p:LangVersion=12.0 -o /app/publish --no-restore \
    -m:1 /nr:false /p:UseSharedCompilation=false

# Giai Ä‘oáº¡n 3: Runtime nháº¹ gá»n cho Render Free
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

RUN apt-get update && apt-get install -y --no-install-recommends libfontconfig1 fonts-dejavu-core && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_ENVIRONMENT=Production
ENV DOTNET_PROCESSOR_COUNT=1
ENV DOTNET_GCServer=0
ENV DOTNET_GCHeapHardLimit=0x10000000
ENV DOTNET_TieredPGO=0
ENV DOTNET_hostBuilder__reloadConfigOnChange=false

COPY --from=backend /app/publish ./
EXPOSE 8080
ENTRYPOINT ["dotnet", "PersonalOpsHub.dll"]
