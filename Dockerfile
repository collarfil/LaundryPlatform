# Clean Wash API - production container

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build

WORKDIR /src

COPY src/Backend/Laundry.Domain/Laundry.Domain.csproj src/Backend/Laundry.Domain/
COPY src/Backend/Laundry.Application/Laundry.Application.csproj src/Backend/Laundry.Application/
COPY src/Backend/Laundry.Infrastructure/Laundry.Infrastructure.csproj src/Backend/Laundry.Infrastructure/
COPY src/Backend/Laundry.Api/Laundry.Api.csproj src/Backend/Laundry.Api/

RUN dotnet restore src/Backend/Laundry.Api/Laundry.Api.csproj

COPY src/Backend/ src/Backend/

RUN dotnet publish src/Backend/Laundry.Api/Laundry.Api.csproj \
    -c Release \
    -o /app \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime

RUN apt-get update \
    && apt-get install -y --no-install-recommends \
        ca-certificates \
        curl \
        gnupg \
        libfontconfig1 \
    && . /etc/os-release \
    && curl -fsSL https://www.postgresql.org/media/keys/ACCC4CF8.asc \
        | gpg --dearmor -o /usr/share/keyrings/pgdg.gpg \
    && echo "deb [signed-by=/usr/share/keyrings/pgdg.gpg] https://apt.postgresql.org/pub/repos/apt ${VERSION_CODENAME}-pgdg main" \
        > /etc/apt/sources.list.d/pgdg.list \
    && apt-get update \
    && apt-get install -y --no-install-recommends postgresql-client-17 \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app

COPY --from=build /app .

RUN mkdir -p /app/backups && chown -R $APP_UID:$APP_UID /app

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    Backups__PgDumpPath=/usr/bin/pg_dump \
    Backups__Directory=/app/backups

EXPOSE 8080

USER $APP_UID

ENTRYPOINT ["dotnet", "Laundry.Api.dll"]
