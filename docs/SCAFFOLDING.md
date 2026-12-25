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

Worker-шаблон уже содержит `Microsoft.Extensions.Hosting`. Остальные runtime-пакеты — только официальные расширения Microsoft.Extensions:

```powershell
dotnet add src/P2Pulse.Collectors/P2Pulse.Collectors.csproj `
  package Microsoft.Extensions.Http --version 10.0.16
dotnet add src/P2Pulse.Collectors/P2Pulse.Collectors.csproj `
  package Microsoft.Extensions.Logging.Abstractions --version 10.0.16
dotnet add src/P2Pulse.Infrastructure/P2Pulse.Infrastructure.csproj `
  package Microsoft.Extensions.Http --version 10.0.16
```

Версии `Microsoft.Extensions.*` в проекте выровнены по `10.0.16`. Если выбранный SDK создал в Worker другую версию `Microsoft.Extensions.Hosting`, выровняйте её с остальными или оставьте совместимую версию своего SDK.

## 4. Что добавлено поверх шаблонов

- `Directory.Build.props`: `LangVersion=14.0`, `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true`.
- `global.json`: `10.0.100` с `rollForward=latestMajor`, чтобы решение собиралось и на более новом установленном SDK.
- В `P2Pulse.Worker.csproj`: ссылки на проекты, копирование `appsettings*.json` в вывод и `RunWorkingDirectory=$(MSBuildProjectDirectory)/../..`, чтобы `dotnet run` из корня писал в `./output`.
- В тестовом проекте: ссылки на проекты, ссылка на `appsettings.json` как на копируемый в вывод файл и тестовые пакеты `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio`.
- Удалены файлы шаблонов `Class1.cs`, `Worker.cs`, `UnitTest1.cs`; их заменил код из `src/` и `tests/`.

## 5. Проверка

```powershell
dotnet restore P2Pulse.slnx
dotnet build P2Pulse.slnx --configuration Release
dotnet test P2Pulse.slnx --configuration Release
dotnet run --project src/P2Pulse.Worker --configuration Release -- --once
```

Ожидаемый результат одного запуска — HTTP 200, файл `output/latest.json` и строка лога `Poll ... Bybit USDT/RUB ...` (на 25.12.2026 стакан RUB пустой, поэтому `orders=0, bestPrice=n/a`). Проверка непустого стакана описана в корневом `README.md`.
