# ==============================================
# Dynamic Report System — 一体化镜像
# 阶段1: 构建 Vue 前端   阶段2: 发布 .NET API   阶段3: 运行
# ==============================================

# ---------- 1. 前端 ----------
FROM node:22-alpine AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci --no-fund --no-audit
COPY web/ ./
RUN npm run build

# ---------- 2. 后端 ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY DynamicReport.slnx ./
COPY src/ ./src/
RUN dotnet restore src/DynamicReport.Api/DynamicReport.Api.csproj
RUN dotnet publish src/DynamicReport.Api/DynamicReport.Api.csproj \
    -c Release -o /app/publish /p:UseAppHost=false

# ---------- 3. 运行时 ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:5000 \
    DOTNET_RUNNING_IN_CONTAINER=true
EXPOSE 5000

COPY --from=build /app/publish ./
# 前端产物直接由 API 的 UseStaticFiles 托管（含 hash 路由，无需 fallback）
COPY --from=web /web/dist ./wwwroot/

RUN mkdir -p /app/wwwroot/exports /app/logs

ENTRYPOINT ["dotnet", "DynamicReport.Api.dll"]
