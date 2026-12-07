# ========== Build Stage ==========
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# 先 restore（layer cache）
COPY src/DynamicReport.Domain/DynamicReport.Domain.csproj src/DynamicReport.Domain/
COPY src/DynamicReport.Application/DynamicReport.Application.csproj src/DynamicReport.Application/
COPY src/DynamicReport.Infrastructure/DynamicReport.Infrastructure.csproj src/DynamicReport.Infrastructure/
COPY src/DynamicReport.Api/DynamicReport.Api.csproj src/DynamicReport.Api/
RUN dotnet restore src/DynamicReport.slnx

# 再 copy 所有源代码
COPY src/ src/
RUN dotnet publish src/DynamicReport.Api/DynamicReport.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:GenerateDocumentationFile=false

# ========== Runtime Stage ==========
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# 时区
ENV TZ=Asia/Shanghai
RUN apt-get update && apt-get install -y tzdata && ln -sf /usr/share/zoneinfo/Asia/Shanghai /etc/localtime && echo "Asia/Shanghai" > /etc/timezone && apt-get clean

# 创建 logs 目录
RUN mkdir -p /app/logs

COPY --from=build /app/publish .

EXPOSE 8080

ENTRYPOINT ["dotnet", "DynamicReport.Api.dll"]
