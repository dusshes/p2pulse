# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore src/P2Pulse.Worker/P2Pulse.Worker.csproj --nologo
RUN dotnet publish src/P2Pulse.Worker/P2Pulse.Worker.csproj \
    --configuration Release \
    --no-restore \
    --nologo \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app
ENV DOTNET_ENVIRONMENT=Production
# Npgsql проверяет наличие GSSAPI при подключении; без библиотеки в лог пишется
# "Cannot load library libgssapi_krb5.so.2", хотя подключение по паролю работает.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build --chown=$APP_UID:$APP_UID /app/publish ./
RUN mkdir -p /app/output && chown $APP_UID:$APP_UID /app/output
USER $APP_UID
ENTRYPOINT ["dotnet", "P2Pulse.Worker.dll"]
