# MedFlow API: multi-stage build. Tasvirlar versiyasi aniq (latest emas).
#   docker build -t medflow-api .
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Avval faqat loyiha fayllari - restore qatlami keshda qoladi
COPY MedFlow.sln ./
COPY MedFlow/MedFlow.csproj MedFlow/
COPY MedFlow.Application/MedFlow.Application.csproj MedFlow.Application/
COPY MedFlow.DataLayer.Repository/MedFlow.DataLayer.Repository.csproj MedFlow.DataLayer.Repository/
COPY MedFlow.Domain/MedFlow.Domain.csproj MedFlow.Domain/
COPY MedFlow.Infrastructure/MedFlow.Infrastructure.csproj MedFlow.Infrastructure/
RUN dotnet restore MedFlow/MedFlow.csproj

COPY . .
RUN dotnet publish MedFlow/MedFlow.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
# Health check uchun curl (aspnet tasvirida yo'q)
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    TZ=Asia/Tashkent
EXPOSE 8080

# Root emas: .NET 8 tasviridagi tayyor "app" foydalanuvchisi
USER $APP_UID

HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
    CMD curl -fsS http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "MedFlow.dll"]
