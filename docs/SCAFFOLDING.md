# Создание каркаса P2Pulse с нуля

Команды ниже создают пустые проекты .NET 10 и связи между ними. Исходный код, `Directory.Build.props`, настройки проектов и конфигурация уже находятся в репозитории; после генерации каркаса их нужно взять из этого репозитория.

Требуется .NET SDK 10.0.1xx или новее. В среде разработки решение проверено на SDK 11.0.101 с `TargetFramework=net10.0` и `LangVersion=14.0`.

## 1. Решение и проекты

Из пустой папки:

```powershell
dotnet new sln -n P2Pulse --format slnx

dotnet new classlib -n P2Pulse.Core           -o src/P2Pulse.Core           -f net10.0 --no-restore
dotnet new classlib -n P2Pulse.Collectors     -o src/P2Pulse.Collectors     -f net10.0 --no-restore
dotnet new classlib -n P2Pulse.Infrastructure -o src/P2Pulse.Infrastructure -f net10.0 --no-restore
dotnet new worker   -n P2Pulse.Worker         -o src/P2Pulse.Worker         -f net10.0 --no-restore
dotnet new xunit    -n P2Pulse.Tests          -o tests/P2Pulse.Tests        -f net10.0 --no-restore

dotnet sln P2Pulse.slnx add `
  src/P2Pulse.Core/P2Pulse.Core.csproj `
  src/P2Pulse.Collectors/P2Pulse.Collectors.csproj `
  src/P2Pulse.Infrastructure/P2Pulse.Infrastructure.csproj `
  src/P2Pulse.Worker/P2Pulse.Worker.csproj `
  tests/P2Pulse.Tests/P2Pulse.Tests.csproj
```

## 2. Ссылки между проектами

```powershell
dotnet add src/P2Pulse.Collectors/P2Pulse.Collectors.csproj `
  reference src/P2Pulse.Core/P2Pulse.Core.csproj

dotnet add src/P2Pulse.Infrastructure/P2Pulse.Infrastructure.csproj `
  reference src/P2Pulse.Core/P2Pulse.Core.csproj

dotnet add src/P2Pulse.Worker/P2Pulse.Worker.csproj `
  reference src/P2Pulse.Core/P2Pulse.Core.csproj `
            src/P2Pulse.Collectors/P2Pulse.Collectors.csproj `
            src/P2Pulse.Infrastructure/P2Pulse.Infrastructure.csproj

dotnet add tests/P2Pulse.Tests/P2Pulse.Tests.csproj `
  reference src/P2Pulse.Core/P2Pulse.Core.csproj `
            src/P2Pulse.Collectors/P2Pulse.Collectors.csproj `
            src/P2Pulse.Infrastructure/P2Pulse.Infrastructure.csproj `
            src/P2Pulse.Worker/P2Pulse.Worker.csproj
```

## 3. Пакеты

Worker-шаблон уже содержит `Microsoft.Extensions.Hosting`. Для существующих runtime-компонентов нужны официальные расширения Microsoft.Extensions, для PostgreSQL — Npgsql и Dapper:

```powershell
dotnet add src/P2Pulse.Collectors/P2Pulse.Collectors.csproj `
  package Microsoft.Extensions.Http --version 10.0.16
dotnet add src/P2Pulse.Collectors/P2Pulse.Collectors.csproj `
  package Microsoft.Extensions.Logging.Abstractions --version 10.0.16
dotnet add src/P2Pulse.Infrastructure/P2Pulse.Infrastructure.csproj `
  package Microsoft.Extensions.Http --version 10.0.16
dotnet add src/P2Pulse.Infrastructure/P2Pulse.Infrastructure.csproj `
  package Microsoft.Extensions.Logging.Abstractions --version 10.0.16
dotnet add src/P2Pulse.Infrastructure/P2Pulse.Infrastructure.csproj `
  package Npgsql --version 10.0.4
dotnet add src/P2Pulse.Infrastructure/P2Pulse.Infrastructure.csproj `
  package Dapper --version 2.1.100
```

Версии `Microsoft.Extensions.*` в проекте выровнены по `10.0.16`. Если выбранный SDK создал в Worker другую версию `Microsoft.Extensions.Hosting`, выровняйте её с остальными или оставьте совместимую версию своего SDK.

## 4. Что добавлено поверх шаблонов

- `Directory.Build.props`: `LangVersion=14.0`, `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true`.
- `global.json`: `10.0.100` с `rollForward=latestMajor`, чтобы решение собиралось и на более новом установленном SDK.
- В `P2Pulse.Worker.csproj`: ссылки на проекты, копирование `appsettings*.json` в вывод и `RunWorkingDirectory=$(MSBuildProjectDirectory)/../..`, чтобы `dotnet run` из корня писал в `./output`.
- В `P2Pulse.Infrastructure.csproj`: `Npgsql`, `Dapper`, `Microsoft.Extensions.Logging.Abstractions` и встроенный ресурс `Postgres/Sql/init.sql` для автоинициализации таблицы `active_orders`.
- В тестовом проекте: ссылки на проекты, ссылка на `appsettings.json` как на копируемый в вывод файл и тестовые пакеты `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio`.
- В корне: `Dockerfile`, `.dockerignore`, `.env.example`, `docker-compose.yml` с `postgres:17-alpine` и worker, а также `scripts/docker-up.ps1` для запуска Docker Desktop и стека на Windows. В `appsettings.json` добавлены `ConnectionStrings:Postgres`, `Output.EnableJsonFile` и `Output.EnablePostgres`.
- Удалены файлы шаблонов `Class1.cs`, `Worker.cs`, `UnitTest1.cs`; их заменил код из `src/` и `tests/`.

## 5. Проверка

```powershell
docker compose up -d --build
dotnet restore P2Pulse.slnx
dotnet build P2Pulse.slnx --configuration Release
dotnet test P2Pulse.slnx --configuration Release
dotnet run --project src/P2Pulse.Worker --configuration Release -- --once
```

Ожидаемый результат `docker compose up -d --build` — healthy-контейнер PostgreSQL 17 на хосте `5433` (внутри сети `postgres:5432`), собранный worker и двадцать строк в таблице `active_orders` (по 10 на сторону). В `docker compose logs worker` должны появиться строки `PostgreSQL snapshot ... inserted=10, updated=0, deactivated=0, elapsedMs=...`; JSON-файлы лежат в volume `p2pulse_output`. Таблица и индексы создаются автоматически при старте. Текущая конфигурация использует `Timestamped`, потому что одновременно опрашиваются обе стороны стакана. Для запуска стека на Windows с уже установленным Docker Desktop можно использовать `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\docker-up.ps1`. Для host-запуска временно задайте `Output__EnablePostgres=false`, если PostgreSQL не нужен.
