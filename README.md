# P2Pulse — MVP v0.1

Локальный консольный Worker Service на .NET 10 / C# 14, который по расписанию получает публичные P2P-стаканы Bybit, OKX, HTX и MEXC для `USDT/VND` (покупка и продажа), приводит объявления к единой модели `P2POrder`, нормализует способы оплаты через справочник в PostgreSQL и сохраняет их в JSON-файлы и PostgreSQL.

Версия MVP намеренно небольшая: один процесс, один или несколько таргетов, без API-ключей и браузерной автоматизации.

## Быстрый старт

### Вариант A — Docker Compose (рекомендуется; так же на VPS)

Нужны Docker Engine/Desktop с Compose и доступ к `api2.bybit.com`. .NET SDK понадобится только для тестов и запуска без контейнера.

```powershell
docker compose up -d --build
docker compose ps
docker compose logs -f worker
```

Compose собирает worker из [Dockerfile](Dockerfile), поднимает `postgres:17-alpine`, дожидается healthcheck и только потом запускает worker. Таблица и индексы создаются автоматически. Данные PostgreSQL лежат в volume `p2pulse_postgres_data`, JSON-файлы — в volume `p2pulse_output` (внутри контейнера `/app/output`). Обновление после изменения кода — `docker compose up -d --build`, остановка без удаления данных — `docker compose down`.

Проверка результатов:

```powershell
docker compose exec postgres psql -U p2pulse -d p2pulse -c "SELECT exchange, token_id, currency_id, side, count(*) FILTER (WHERE is_active) AS active, count(*) AS total, min(price), max(price) FROM active_orders GROUP BY exchange, token_id, currency_id, side ORDER BY side;"
docker compose logs --tail 30 worker
docker compose exec worker ls -l /app/output
```

Чтобы забрать JSON-файлы из volume на хост: `docker compose cp worker:/app/output/. .\output\`. На Windows helper [scripts/docker-up.ps1](scripts/docker-up.ps1) сам запускает Docker Desktop, ждёт движок, собирает образы, поднимает стек и печатает логи:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\docker-up.ps1
```

`-ExecutionPolicy Bypass` нужен, потому что скрипт не подписан; системная политика PowerShell не меняется.

### Вариант B — worker на хосте

Нужны .NET SDK 10.0.1xx или новее с поддержкой C# 14 и PostgreSQL P2Pulse, доступный на `localhost:5433` (например, `docker compose up -d postgres`; worker в Compose при этом не запускайте, чтобы не было двух опросов).

```powershell
dotnet restore P2Pulse.slnx
dotnet build P2Pulse.slnx --configuration Release
dotnet test P2Pulse.slnx --configuration Release
```

Один цикл опроса и выход:

```powershell
dotnet run --project src/P2Pulse.Worker --configuration Release -- --once
```

Постоянный фоновый воркер:

```powershell
dotnet run --project src/P2Pulse.Worker --configuration Release
```

Первый опрос выполняется сразу. Следующие — через `PeriodicTimer` с интервалом из конфигурации (сейчас 30 секунд) и случайным смещением от −3 до −1 или от +1 до +3 секунд. Остановка — `Ctrl+C`.

Проверка последних снимков в PowerShell (в режиме `Timestamped` каждый опрос создаёт отдельные файлы для Buy и Sell):

```powershell
Get-ChildItem .\output\bybit_usdt_vnd_*.json |
  Sort-Object LastWriteTime |
  Select-Object -Last 2 |
  ForEach-Object { $_.Name; Get-Content $_.FullName -Raw }
```

`dotnet run` задаёт рабочей директорией корень репозитория, поэтому `Output.Directory = "output"` указывает на `./output` в корне. В контейнере тот же относительный путь соответствует `/app/output` внутри volume.

Текущий `appsettings.json` включает оба приёмника: `Output.EnableJsonFile = true` и `Output.EnablePostgres = true`. При первом запуске приложение само создаёт таблицу `active_orders` и индексы, поэтому ручной SQL для старта не нужен. Если PostgreSQL пока не нужен, установите `Output.EnablePostgres = false` или временно переопределите `Output__EnablePostgres=false`; JSON-файлы продолжат писаться.

### Порты PostgreSQL

| Назначение | Адрес на хосте | Примечание |
| --- | --- | --- |
| Уже установленный локальный PostgreSQL (не P2Pulse) | `5432` | Не используется и не изменяется проектом |
| PostgreSQL 17 из `docker-compose.yml` | `5433` | Проброс `5433 → 5432`; меняется переменной `POSTGRES_PORT` в `.env` |
| Worker внутри Compose | `postgres:5432` | Внутренняя сеть Docker, хост-порт не используется |

Host-запуск worker использует `localhost:5433` из `appsettings.json`. Контейнерный worker получает строку подключения через переменную окружения и ходит в сервис `postgres` по внутреннему порту `5432`. Поэтому проектный PostgreSQL не конфликтует с уже установленным PostgreSQL на `5432`.

### Текущая конфигурация и живые биржи

В [appsettings.json](src/P2Pulse.Worker/appsettings.json) включены четыре биржи и восемь таргетов `USDT/VND` (по два на биржу): `Side: "0"` — **Buy**, `Side: "1"` — **Sell**. Глубина стакана у всех таргетов — **20 ордеров на сторону** (`PageSize = 20`). Интервал всех четырёх бирж — 30 секунд; к нему добавляется джиттер ±1–3 секунды. Все таргеты активны, поэтому `Output.Mode = "Timestamped"`: успешный опрос создаёт `output/{exchange}_usdt_vnd_<UTC timestamp>.json`, а при совпадении миллисекунды — файл с суффиксом `_2`.

Живая проверка контейнерного worker с глубиной 20 26.12.2026 в 13:20 UTC:

| Биржа | Buy: `side` | Buy: `bestPrice` | Sell: `side` | Sell: `bestPrice` | Ордеров на сторону |
| --- | --- | --- | --- | --- | --- |
| Bybit | `"0"` | 31 188 VND | `"1"` | 26 320 VND | 20 |
| OKX | `"0"` | 26 326 VND | `"1"` | 25 799 VND | 20 |
| HTX | `"0"` | 26 222 VND | `"1"` | 26 299 VND | 20 |
| MEXC | `"0"` | 26 325 VND | `"1"` | 25 200 VND | 20 |

Все восемь запросов вернули HTTP 200 и по 20 ордеров. Цены меняются, поэтому таблица — снимок на момент проверки. После исправления OKX Buy читает `data.buy`, Sell — `data.sell`; у MEXC удалены промо- и zero-history объявления, Buy отсортирован по убыванию, Sell — по возрастанию цены. В живом снимке `bestPrice` Buy может быть выше Sell (Bybit 31 188 против 26 320; OKX 26 326 против 25 799; MEXC 26 325 против 25 200): это реальные объявления с историей, а не перепутанные стороны. Единый маппинг сторон и сортировка соблюдены, но рыночные цены могут пересекаться; жёсткое условие `Buy < Sell` без дополнительной ценовой фильтрации не гарантируется.

Пример снимка Bybit Buy (проверка 25.12.2026 в 14:06 UTC):

```json
{
  "exchange": "Bybit",
  "tokenId": "USDT",
  "currencyId": "VND",
  "side": "0",
  "collectedAt": "2026-12-25T14:06:20.2309913+00:00",
  "bestPrice": 26305,
  "orderCount": 10,
  "orders": [
    {
      "id": "2133093736168189952",
      "merchantId": "0",
      "merchantName": "kenate",
      "price": 26305,
      "availableQuantity": 4238.167,
      "minAmount": 25000000,
      "maxAmount": 80000000,
      "paymentMethodIds": ["672"],
      "tradeCount": 89,
      "completionRate": 96,
      "isVerified": true,
      "isOnline": true,
      "avgReleaseTimeMinutes": null
    }
  ]
}
```

### OKX, HTX и MEXC: контракты и отличия от исходного описания

- **OKX.** `GET {BaseUrl}/v3/c2c/tradingOrders/books?...`; `BaseUrl = https://okx.com` отвечает 301 на `https://www.okx.com`, и `HttpClient` автоматически следует редиректу. Внутренний Buy → `side=buy` → массив `data.buy`, внутренний Sell → `side=sell` → `data.sell`. `code` принимается числом или строкой и должен быть `0`. `completedRate` приходит долей и умножается на 100. У OKX нет параметра размера страницы, поэтому коллектор ограничивает выдачу `target.PageSize` сам.
- **HTX.** `GET {BaseUrl}/-/x/otc/v1/data/trade-market?...`; `BaseUrl = https://htx.com` также редиректит на `www.htx.com`. Внутренний Buy → `tradeType=buy`, Sell → `tradeType=sell`; живой API подтвердил, что `buy` отдаёт нижнюю группу цен, а `sell` — верхнюю. Словарь монет: `USDT=2`, `BTC=1`, `ETH=3`. **Для VND используется `currency=5`**: живая проверка показала USDT/VND по ценам 26 131–26 666 и лимитам 10–990 млн VND, тогда как `currency=45` из исходного описания отдаёт другой фиатный рынок с ценами 46–60. В коде также есть `RUB=11`, `EUR=14`, `KZT=57`, `USD=2`, `UAH=41`; неизвестный код выбрасывает `P2PCollectorException`. Успех — `code == 200` и `success != false`; `payMethods[].payMethodId` используется как основной источник ID оплаты, при его отсутствии — строка `payMethod`. Страница API содержит фиксированные 10 объявлений, поэтому для глубины 20 коллектор запрашивает `currPage=1`, затем `currPage=2` (до `totalPage` или набора `target.PageSize`) и склеивает результаты.
- **MEXC.** Старый `https://mexc.com/api/market` уже недоступен (301/404), поэтому используется актуальный публичный web endpoint `https://www.mexc.com/api/platform/p2p/api/market`. Ему нужны `coinId` для USDT (`128f589271cb4951b03e71e6323eb7be`), `pageSize`, сортировка `adOrderSort=1` для BUY и `0` для SELL, а также заголовки `language: en-US`, `X-Client: H5`, `x-platform-type: h5`. `SocketsHttpHandler` сохраняет cookie-сессию MEXC между запросами, а коллектор сериализует одновременные HTTP-вызовы BUY/SELL, чтобы второй запрос не получил 403 до установки cookie. Внутренний Buy → `tradeType=BUY`, Sell → `tradeType=SELL`. Актуальный ответ вложенный (`merchant.memberId`, `merchant.nickName`, `merchantStatistics.doneLastMonthCount`, `thirtyDayCompletionRate`), но DTO также принимает плоские поля из исходного описания. `payMethod` может быть строкой через запятую или массивом; доля выполнения ≤ 1 переводится в проценты. Успешный `code` — `0` (для совместимости принимается и `200`). Перед выдачей коллектор отбрасывает любое объявление с непустым `orderTag` (закреплённые, бонусные и new-user промо: `mc_merchant_featured_ads`, `mc_merchant_new_user_exclusive`, `mc_p2p_tags_buy_get_fee` и т.п.), а также объявления с `orders_count <= 0` или `completion_rate <= 0`. Оставшиеся Buy сортируются по убыванию цены, Sell — по возрастанию; только после этого применяется `target.PageSize`. Чтобы после фильтрации оставалось достаточно строк, запрос использует `pageSize = min(100, target.PageSize * 3)`.
- **Характеристики мерчанта.** В `P2POrder` добавлены `IsVerified`, `IsOnline` и `AvgReleaseTimeMinutes`; они уже приходят в ответе стакана и сохраняются в JSON и `active_orders`. Bybit: `authStatus == 1` или `isBA == true`, `isOnline`, `avgReleaseTime > 0`. OKX: `userType == "certified"`, `isOnline`, `avgReleaseTime` в секундах переводится в минуты с округлением до 2 знаков. HTX: `merchantLevel >= 1` или `isVip == true`, `isOnline == 1`/`online == 1` (поддерживается и bool), `avgPayTime`/`payTime > 0`. MEXC: `merchantType >= 1` (число или строка, а также живые tier-значения `merchant`/`biz`/`prime`) или `isVerified == true`, `isOnline` с дефолтом `true` при отсутствии явного `false`, `avgReleaseTime > 0`; поля ищутся и на верхнем уровне, и в `merchant`. Новые необязательные поля читаются через мягкий `JsonElement`-парсер: отсутствие или неожиданный тип даёт `false`/`null`, а не `P2PCollectorException`.

Живая проверка 26.12.2026 14:00 UTC подтвердила безопасную миграцию существующей `active_orders` и заполнение новых колонок: Bybit — 8 verified из 20 на Buy, HTX — 12, MEXC — 8 (tier-значения `merchantType`); `is_online` у Bybit 8/13, у HTX и MEXC — 20/20 (MEXC по умолчанию `true`). OKX сейчас отдаёт `userType = common/all` и не передаёт `isOnline`, поэтому там `false`. Ни один живой ответ на момент проверки не содержал `avgReleaseTime`/`avgPayTime`/`payTime`, поэтому `avg_release_time_minutes` остался `NULL`; маппинг положительных значений и секунд OKX проверен фикстурами.

Все три коллектора возвращают `P2PCollectionResult` с HTTP-статусом и `IReadOnlyList<P2POrder>`, ограничивают выдачу `target.PageSize` и при ошибке кода API, HTTP или невалидном объявлении выбрасывают `P2PCollectorException`. В `P2Pulse.Core` добавлен `IPaymentMethodNormalizer`, поллер вызывает его перед записью снимка, а `PaymentMethodSyncService` раз в сутки обновляет справочник способов оплаты. Используется существующий enum `P2PSide` — имени `P2POrderSide` в репозитории не было.

## Структура решения

```text
P2Pulse.slnx
Directory.Build.props            LangVersion 14.0, Nullable, TreatWarningsAsErrors
global.json                      .NET SDK 10.0.100+, rollForward latestMajor
docker-compose.yml               PostgreSQL 17 для локального запуска
src/
  P2Pulse.Core/                  модели, интерфейсы (включая IPaymentMethodNormalizer), NoProxyProvider, JSON-конвертер стороны
  P2Pulse.Collectors/            коллекторы и DTO Bybit, OKX, HTX, MEXC + общие конвертеры JSON
  P2Pulse.Infrastructure/        HTTP-фабрика, sink-и, PostgresPaymentMethodNormalizer, хранилище и парсеры справочников
  P2Pulse.Worker/                Program, BackgroundService, PaymentMethodSyncService, расписание, конфигурация
tests/
  P2Pulse.Tests/                 xUnit-тесты
docs/
  SCAFFOLDING.md                 команды dotnet для создания каркаса с нуля
output/                          создаётся приложением, не коммитится
```

Зависимости направлены внутрь: `Core` не ссылается ни на один проект, `Collectors` и `Infrastructure` зависят только от `Core`, а `Worker` собирает всё вместе. Конкретные биржи и хранилища не известны ядру.

## Конфигурация

Рабочая конфигурация — [appsettings.json](src/P2Pulse.Worker/appsettings.json). Она копируется в каталог сборки. Структура корня:

| Секция | Поля | Назначение |
| --- | --- | --- |
| `ConnectionStrings` | `Postgres` | Строка подключения Npgsql. Обязательна, если `Output.EnablePostgres = true`. |
| `Exchanges` | `Name`, `Enabled`, `BaseUrl`, `Endpoint`, `PollingIntervalSeconds`, `DefaultHeaders` | Площадка и её HTTP-профиль. `Name` связывает запись с коллектором. |
| `Targets` | `Exchange`, `TokenId`, `CurrencyId`, `Side`, `PageSize` | Что и в какую сторону опрашивать. `Side`: `"0"` — Buy, `"1"` — Sell. |
| `Output` | `Directory`, `Mode`, `LatestFileName`, `EnableJsonFile`, `EnablePostgres` | `LatestOnly` перезаписывает `latest.json`; `Timestamped` создаёт `<exchange>_<pair>_<timestamp>.json`. Два флага независимо включают JSON-приёмник и PostgreSQL. |

Ограничения валидатора: `PollingIntervalSeconds` от 4 до 86400 (нижняя граница нужна, чтобы отрицательный джиттер не сделал интервал неположительным), `PageSize` от 1 до 300. `LatestOnly` допускает только один активный таргет; для нескольких таргетов, как в текущей конфигурации с Buy и Sell, используется `Timestamped`. Дублирующиеся имена бирж, ссылки на выключенную биржу и небезопасное `LatestFileName` отклоняются до первого запроса.

JSON-файлы называются по бирже, паре и UTC-времени, например `okx_usdt_vnd_20261225T153730748Z_2.json`. Запись всегда идёт через временный файл в той же директории, поэтому читатель не увидит недописанный JSON. Для одной стороны можно вернуться к `LatestOnly` и перезаписываемому `latest.json`.

`EnableJsonFile` включает `JsonFileOrderSink`, `EnablePostgres` — `PostgresOrderSink`. Если включены оба (как в текущем `appsettings.json`), `IOrderSink` разрешается в `CompositeOrderSink`, который последовательно вызывает JSON-приёмник, затем PostgreSQL. Если включён один флаг, используется только соответствующий sink; если оба выключены, валидатор не даст запустить приложение. При `EnablePostgres = true` без непустой строки `ConnectionStrings:Postgres` запуск завершается ошибкой с понятным сообщением.

Любое значение можно переопределить переменной окружения или аргументом командной строки, например `Exchanges__0__PollingIntervalSeconds=60`, `Output__EnablePostgres=false` или `--Output:Mode Timestamped`. Строка подключения для host-запуска: `ConnectionStrings__Postgres="Host=localhost;Port=5433;Database=p2pulse;Username=p2pulse;Password=p2pulse"`.

## PostgreSQL

Стек: **Npgsql 10.0.4** и **Dapper 2.1.100**. `NpgsqlDataSource` держит пул соединений, Dapper выполняет параметризованный SQL без change tracker и лишних сущностей EF Core. Для текущего объёма это проще и прозрачнее; upsert идёт одним набором строк, а не отдельным запросом на каждый ордер.

### Схема и автоинициализация

Встроенный SQL-скрипт [init.sql](src/P2Pulse.Infrastructure/Postgres/Sql/init.sql) создаёт три таблицы:

- `active_orders` — `id uuid PRIMARY KEY DEFAULT gen_random_uuid()`, `payment_methods jsonb`, `completion_rate numeric(5, 2)`, `is_verified boolean DEFAULT false`, `is_online boolean DEFAULT false`, `avg_release_time_minutes numeric(10, 2) NULL`, `first_seen_at timestamptz`, `last_seen_at timestamptz` и остальные колонки снимка; индексы `ux_exchange_order` по `(exchange, external_order_id)` и частичный `ix_active_orders_book_active` по `(exchange, token_id, currency_id, side) WHERE is_active`;
- `payment_method_mappings` — `id SERIAL`, `exchange VARCHAR(32)`, `raw_code VARCHAR(128)`, `raw_name VARCHAR(256) NULL`, `canonical_code VARCHAR(64)`, `is_mapped BOOLEAN DEFAULT FALSE`, `created_at TIMESTAMPTZ DEFAULT NOW()`; уникальный индекс `ux_payment_mapping_exchange_code` по `(exchange, raw_code)` и частичный `ix_payment_mapping_unmapped` по `is_mapped WHERE is_mapped = FALSE`;
- `system_state` — `key VARCHAR(64) PRIMARY KEY`, `value TEXT`, `updated_at TIMESTAMPTZ DEFAULT NOW()`.

Для существующей локальной базы `init.sql` дополнительно выполняет безопасные `ALTER TABLE active_orders ADD COLUMN IF NOT EXISTS is_verified ...`, `... is_online ...` и `... avg_release_time_minutes ...`, поэтому данные и старые строки не теряются.

При `Output.EnablePostgres = true` hosted service `PostgresInitializationService` вызывает `PostgresSchemaInitializer` до старта первого опроса или `--once` цикла. Скрипт идемпотентен (`CREATE ... IF NOT EXISTS`), поэтому ручные миграции и `psql` для первого запуска не нужны. Если база недоступна на старте, приложение завершает запуск с ошибкой инициализации — это единственный обязательный шаг перед опросом. При `EnablePostgres = false` ни подключение, ни инициализация не выполняются.

[docker-compose.yml](docker-compose.yml) поднимает два сервиса. `postgres` использует `postgres:17-alpine`, базу/пользователя `p2pulse`, пароль из `POSTGRES_PASSWORD` (по умолчанию `p2pulse`), проброс `${POSTGRES_PORT:-5433}:5432` и volume `p2pulse_postgres_data`. `worker` собирается из [Dockerfile](Dockerfile), стартует только после healthy-статуса PostgreSQL, получает `ConnectionStrings__Postgres` с адресом `postgres:5432` и пишет JSON в volume `p2pulse_output`. Для обоих сервисов включены `restart: unless-stopped` и ротация Docker-логов.

Пример переменных — [.env.example](.env.example). Учётные данные в `appsettings.json` и compose предназначены только для локальной разработки; на VPS смените `POSTGRES_PASSWORD`, не публикуйте порт PostgreSQL наружу без необходимости и задайте секреты через `.env` или окружение. Для стандартного `5432` на хосте установите `POSTGRES_PORT=5432` и при необходимости переопределите `ConnectionStrings__Postgres` для host-запуска.

### Нормализация платежных методов и суточная синхронизация

`P2PulsePoller` после получения стакана и перед формированием `OrderBookSnapshot` для каждого ордера вызывает `IPaymentMethodNormalizer.NormalizeAsync(exchange.Name, order.PaymentMethodIds)`. Нормализованные коды сохраняются и в JSON, и в PostgreSQL (`active_orders.payment_methods`).

- При `Output.EnablePostgres = true` зарегистрирован `PostgresPaymentMethodNormalizer`. Он держит `ConcurrentDictionary<(string Exchange, string RawCode), string>`, при первом вызове загружает `payment_method_mappings` и перечитывает таблицу раз в 60 секунд, поэтому ручные исправления в БД подхватываются без рестарта. Неизвестный код получает временный `canonical_code = "{EXCHANGE}_{RAWCODE}"` и `is_mapped = false` через `INSERT ... ON CONFLICT (exchange, raw_code) DO NOTHING`; возвращаются `Distinct` канонические коды в верхнем регистре. Если во время гонки уже появилась ручная запись, нормализатор читает и кеширует её фактический `canonical_code`.
- При `Output.EnablePostgres = false` регистрируется `PassthroughPaymentMethodNormalizer`, который возвращает исходные ID без обращения к БД.
- Генерация `canonical_code` вынесена в чистый `CanonicalPaymentCodeBuilder` с тремя уровнями. **Синоним (`is_mapped = true`):** регистронезависимый поиск подстроки по `raw_name` с нормализацией пробелов/тире — `Bank Transfer`/`Banks transfer`/`Bank Account`/`Chuyển khoản ngân hàng → BANK_TRANSFER`, `Vietcombank`/`VCB → VIETCOMBANK`, `Techcombank`/`TCB → TECHCOMBANK`, `MB Bank`/`MB – NH Quân đội`/`MBBank → MB_BANK`, `VIB → VIB`, `ACB → ACB`, `BIDV → BIDV`, `Vietinbank`/`VietinBank → VIETINBANK`, `MoMo → MOMO`, `ZaloPay → ZALOPAY`, `ViettelPay`/`Viettel Money → VIETTEL_PAY`. **Нет синонима, но есть `raw_name`:** название преобразуется в `UPPER_SNAKE_CASE` (скобки/спецсимволы удаляются, пробелы/дефисы/тире дают `_`, повторы схлопываются, края обрезаются, максимум 64 символа), например `ShopeePay → SHOPEEPAY`, и остаётся `is_mapped = false`. **Пустой `raw_name`:** технический `{EXCHANGE}_{RAW_CODE}`, `is_mapped = false`. Синонимы имеют приоритет: `Banks transfer (Vietnam)` как `raw_name` содержит синоним `Banks transfer` и получает `BANK_TRANSFER`; чистая функция преобразования названия для этой же строки даёт `BANKS_TRANSFER_VIETNAM`.
- Upsert справочника обновляет `raw_name` всегда. Для всех строк с `is_mapped = false` он заменяет `canonical_code = EXCLUDED.canonical_code` и `is_mapped = EXCLUDED.is_mapped`; строка с ручным `is_mapped = true` сохраняет свои `canonical_code` и `is_mapped`.
- При старте `PaymentMethodSyncService` пересчитывает `canonical_code` для существующих строк с `is_mapped = false` и непустым `raw_name`, обновляет изменившиеся строки тем же upsert и принудительно перечитывает кеш нормализатора. Это позволяет новым правилам сразу примениться к уже скачанным данным без ожидания следующих суток или ручного CLI.

`PaymentMethodSyncService` запускается при старте воркера и далее раз в календарные сутки в **00:05 UTC** (через `PeriodicTimer` с расчётом задержки до следующих 00:05). Перед синхронизацией он читает `system_state['payment_methods_last_sync_date']`; если там текущая дата `yyyy-MM-dd`, синхронизация пропускается до следующих суток. Справочники запрашиваются через именованные `HttpClient` включённых бирж:

| Биржа | Запрос | Путь в ответе |
| --- | --- | --- |
| Bybit | `POST {BaseUrl}/fiat/otc/configuration/queryAllPaymentList`, тело `{}` | `result.paymentConfigVo[]`: `paymentType`, `paymentName` |
| OKX | `GET {BaseUrl}/v3/c2c/configs/receipt/templates?quoteCurrency=VND` (уникальные валюты OKX-таргетов; текущая — VND) | `data[]`: `paymentMethod`, `paymentMethodDescription` |
| HTX | `GET {BaseUrl}/-/x/otc/v1/data/config-list?type=pay` | `data.payMethod[]`; парсер также принимает `data.payMethods[]` из исходного описания: `payMethodId`, `name` |
| MEXC | `GET {BaseUrl}/api/platform/p2p/api/payment/method` | `data[]`: `id`, `name` |

Фактические BaseUrl берутся из `Exchanges` (`https://api2.bybit.com`, `https://okx.com`, `https://htx.com`, `https://www.mexc.com`); OKX/HTX редиректят на `www`, и `HttpClient` следует редиректу. Ошибка или пустой ответ одной биржи логируется и не прерывает остальные и не роняет процесс. Если хотя бы одна биржа синхронизировалась успешно, записывается текущая UTC-дата в `system_state`, логируются количества `loaded/autoMapped/inserted/updated` и принудительно обновляется кеш нормализатора.

Живая проверка 26.12.2026: первичная синхронизация загрузила **751** способ Bybit, **53** OKX (VND), **569** HTX и **653** MEXC — всего **2026**; после обновления логики стартовый пересчёт обработал **1942** неразмеченные строки с `raw_name`, дополнительно авто-размечено **9** (итого mapped: Bybit 30, OKX 11, HTX 20, MEXC 26). Например, `OKX/ShopeePay` теперь `SHOPEEPAY` (`is_mapped = false`), `MEXC/Bank Account` → `BANK_TRANSFER` (`true`), `OKX/VIB` → `VIB` (`true`), а `Bybit/696` без названия остался `BYBIT_696` (`false`). После обновления кеша `active_orders` получили новые коды: `SHOPEEPAY` появился у OKX, `BANK_TRANSFER` — у MEXC/Bybit/HTX. `system_state` содержит `payment_methods_last_sync_date = 2026-12-26`, следующий запуск назначен на `2026-12-27 00:05 UTC`; ручная разметка (`is_mapped = true`) upsert'ом не перезаписывается.

### Upsert, деактивация и транзакция

`PostgresOrderSink.SaveAsync` получает тот же `OrderBookSnapshot`, что и `JsonFileOrderSink`:

1. Открывает соединение из `NpgsqlDataSource` и транзакцию.
2. Передаёт все ордера снимка одним JSON-параметром в `jsonb_to_recordset` и выполняет один `INSERT ... ON CONFLICT (exchange, external_order_id) DO UPDATE`. Для существующей строки обновляются `merchant_id`, `merchant_name`, `token_id`, `currency_id`, `side`, `price`, `available_amount`, `min_limit`, `max_limit`, `payment_methods`, `orders_count`, `completion_rate`, `is_verified`, `is_online`, `avg_release_time_minutes`, `is_active = true` и `last_seen_at = NOW()`. `first_seen_at` в `DO UPDATE` не входит и сохраняется.
3. По `RETURNING (xmax = 0)` считает вставленные и обновлённые строки.
4. В той же транзакции выполняет `UPDATE active_orders SET is_active = FALSE` для той же книги (`exchange`, `token_id`, `currency_id`, `side`), где `is_active = TRUE` и `external_order_id` отсутствует в свежем ответе. Если список пуст, деактивируются все активные строки этой книги; другие пары и стороны не затрагиваются.
5. Делает `COMMIT`. При исключении транзакция откатывается, ошибка логируется и пробрасывается в `P2PulsePoller`: процесс продолжает работать, а JSON-приёмник (если включён) к этому моменту уже сохранил снимок.

Лог записи в PostgreSQL:

```text
PostgreSQL snapshot Bybit USDT/VND side=0: inserted=10, updated=0, deactivated=0, elapsedMs=238.6
PostgreSQL snapshot Bybit USDT/VND side=1: inserted=10, updated=0, deactivated=0, elapsedMs=4.7
```

`inserted` — новые объявления, `updated` — уже существовавшие, `deactivated` — закрытые ордера этой книги, `elapsedMs` — время транзакции записи.

Сценарий проверен на PostgreSQL 18.6: первый запуск вставил по 10 ордеров Buy и Sell; повторный дал `inserted=0, updated=10, deactivated=0` и сохранил `first_seen_at` при обновлении `last_seen_at`; специально добавленная устаревшая строка получила `is_active = false`; пустой стакан отдельной книги RUB деактивировал только её строки и не затронул VND.

## Как устроен опрос

1. `P2PulseWorker` получает активные таргеты через `P2PulsePoller`, запускает отдельный цикл на каждый таргет и сразу делает первый запрос.
2. Целевой интервал следующего запроса — `PollingIntervalSeconds + jitter` от начала предыдущего запроса. Смещение выбирается `RandomPollingJitter` из `{−3, −2, −1, +1, +2, +3}` секунд, а оставшееся после ответа время выдерживается через `PeriodicTimer`.
3. `BybitP2PCollector` отправляет POST через именованный клиент `IHttpClientFactory`, разбирает `result.items` и возвращает `P2POrder[]` вместе с HTTP-статусом.
4. `P2PulsePoller` нормализует `PaymentMethodIds` каждого ордера через `IPaymentMethodNormalizer`, формирует `OrderBookSnapshot`, передаёт его в `IOrderSink` и пишет в `ILogger` строку с временем начала запроса, HTTP-статусом, числом объявлений, лучшей ценой и путём к файлу.
5. Ошибки HTTP, API-кода, разбора или записи в JSON/PostgreSQL перехватываются в `P2PulsePoller`, логируются и не завершают процесс. Следующий тик продолжает работу. Некорректный ответ не сохраняется частично.

Пример строки лога:

```text
Poll 2026-12-25T14:06:19.642Z Bybit USDT/VND side=0: HTTP 200, orders=10, bestPrice=26305, saved=C:\repos\p2pulse\output\bybit_usdt_vnd_20261225T140620230Z.json; postgres:active_orders[Bybit USDT/VND side=0]
Poll 2026-12-25T14:06:20.511Z Bybit USDT/VND side=1: HTTP 200, orders=10, bestPrice=26330, saved=C:\repos\p2pulse\output\bybit_usdt_vnd_20261225T140620697Z.json; postgres:active_orders[Bybit USDT/VND side=1]
```

Лучшая цена в снимке — максимальная для Buy и минимальная для Sell; для пустого стакана она равна `null`.

### HTTP и маскировка

- `IHttpClientFactory` создаёт отдельный именованный клиент на каждую включённую биржу; заголовки берутся из `DefaultHeaders`.
- `SocketsHttpHandler`: `AutomaticDecompression = All` (GZip, Deflate, Brotli), `EnableMultipleHttp2Connections = true`, ограниченное время соединения и переиспользование пула. Запрос предпочитает HTTP/2 с откатом на HTTP/1.1, если сервер его не поддерживает.
- В конфигурации заданы `User-Agent`, `Accept`, `Accept-Language`, `Origin`, `Referer`, `Sec-Ch-Ua`, `Sec-Ch-Ua-Mobile`, `Sec-Ch-Ua-Platform`, `Sec-Fetch-Dest`, `Sec-Fetch-Mode`, `Sec-Fetch-Site`. `Accept-Encoding` добавляет сам обработчик декомпрессии.
- Таймаут одного запроса — 15 секунд. Ошибка таймаута логируется как ошибка опроса.

Заголовки и джиттер лишь делают трафик похожим на запросы веб-клиента и снижают синхронность. Это не обход CAPTCHA, JS-челленджей или иных защит, и он не гарантируется. Публичный веб-эндпоинт не является стабильным контрактом и может измениться; используйте его с учётом правил Bybit и разумной частоты запросов.

### Эндпоинт и сопоставление полей

В [официальной документации Bybit P2P](https://bybit-exchange.github.io/docs/p2p/ad/online-ad-list) указан `POST /v5/p2p/item/online`, но в проверке 25.12.2026 он требует API-ключ (`ret_code=10001, apiKey is missing`). Поэтому MVP использует публичный веб-эндпоинт, который вызывает сама P2P-страница Bybit:

```text
POST https://api2.bybit.com/fiat/otc/item/online
Origin: https://www.bybit.com
Referer: https://www.bybit.com/
```

Тело запроса содержит ровно гостевые поля веб-клиента: `userId`, `tokenId`, `currencyId`, `payment`, `side`, `size`, `page`, `amount`, `authMaker`, `canTrade`. `payment` — пустой массив, `page` — `"1"`. API-ключи и собственная авторизация не используются; `SocketsHttpHandler` по умолчанию хранит Cookies, которые может прислать сервер.

| Bybit `result.items[]` | `P2POrder` | Комментарий |
| --- | --- | --- |
| `id` | `Id` | Строковый ID объявления |
| `userId` | `MerchantId` | Идентификатор мерчанта; в PostgreSQL хранится как `merchant_id` |
| `nickName` | `MerchantName` | Никнейм мерчанта |
| `price` | `Price` | `decimal`, цена за единицу токена |
| `lastQuantity` | `AvailableQuantity` | Доступный объём токена |
| `minAmount`, `maxAmount` | `MinAmount`, `MaxAmount` | Лимиты в фиате |
| `payments` | `PaymentMethodIds` | Массив ID способов оплаты |
| `recentOrderNum` | `TradeCount` | Число недавних сделок |
| `recentExecuteRate` | `CompletionRate` | Процент выполнения |

Bybit отдаёт часть чисел строками, а часть — JSON-числами, поэтому DTO принимает оба варианта. Если обязательное поле отсутствует или значение явно некорректно (например, цена ≤ 0), коллектор выбрасывает `P2PCollectorException`, а снимок не пишется.

## Расширение

### Новая биржа без изменений ядра и Worker

1. Создайте в `P2Pulse.Collectors` новый публичный класс, реализующий `IP2PCollector`. Например, `GateP2PCollector` со свойством `ExchangeName => "GATE"`. Конструктор может принимать `IHttpClientFactory`, `ILogger<T>` и другие сервисы DI. Получите клиент через `httpClientFactory.CreateClient(P2PulseHttpClients.ForExchange(ExchangeName))` — он уже настроен заголовками и обработчиком из конфигурации.
2. В `CollectAsync` выполните запрос к API новой биржи и верните `P2PCollectionResult` с `HttpStatusCode` и `IReadOnlyList<P2POrder>`.
3. Добавьте объект в `Exchanges` (с нужными `BaseUrl`, `Endpoint`, `DefaultHeaders`) и таргет в `Targets`.

`AddP2PCollectors()` сканирует сборку `P2Pulse.Collectors` и автоматически регистрирует все публичные неабстрактные реализации `IP2PCollector`. Регистрировать класс в `Program.cs`, менять `Core` или `P2PulseWorker` не нужно.

### Прокси

`IProxyProvider` и заглушка `NoProxyProvider` уже есть в `Core` и зарегистрированы в DI. Сейчас заглушка всегда возвращает `null`; `SocketsHttpHandler` создаётся без прокси. Будущий пул можно подключить в `P2Pulse.Infrastructure`, заменив регистрацию `IProxyProvider` и настроив `SocketsHttpHandler.Proxy` для именованных клиентов.

## Тесты

```powershell
dotnet test P2Pulse.slnx --configuration Release
```

91 тест покрывает запросы, параметры и маппинг живых форматов Bybit, OKX, HTX и MEXC, включая `isVerified`, `isOnline` и `avgReleaseTimeMinutes`, пагинацию HTX, ошибки HTTP/API/данных, словари HTX, парсеры справочников всех четырёх бирж, все три уровня `CanonicalPaymentCodeBuilder` (синонимы, `UPPER_SNAKE_CASE` из `raw_name`, технический код), кеш нормализатора, его 60-секундное обновление, автосоздание и дедупликацию кодов, интеграцию нормализатора в `P2PulsePoller`, оба режима `JsonFileOrderSink`, атомарную перезапись, коллизии имён и одновременную публикацию Buy/Sell, `CompositeOrderSink`, независимую регистрацию JSON/PostgreSQL sink-ов, привязку реального `appsettings.json`, валидатор конфигурации, джиттер, автоматическую регистрацию всех четырёх коллекторов сканированием, заголовки именованного клиента и параметры `SocketsHttpHandler`. Автоматические тесты не требуют Docker или базы данных; SQL-сценарий и контейнерный стек дополнительно проверены вживую (результаты выше).

## Команды создания каркаса

Полный список команд `dotnet new` / `dotnet sln` / `dotnet add` для пустой папки — в [docs/SCAFFOLDING.md](docs/SCAFFOLDING.md).

## Ограничения MVP

- Глубина ограничена `PageSize` (сейчас 20 ордеров на сторону). HTX читает несколько страниц до набора `PageSize`; OKX обрезает ответ сам, MEXC запрашивает страницу с запасом и фильтрует. Дедупликации между циклами и хранения полной истории снимков нет.
- Нет повторов при ошибке и очереди: следующий запрос будет только по расписанию.
- JSON-файлы не ротируются и не удаляются автоматически. При восьми таргетах создаётся до 16 файлов примерно раз в 30 секунд, поэтому для долгой работы на VPS нужна ротация/очистка JSON или `Output.EnableJsonFile=false`. PostgreSQL хранит текущее состояние объявлений и `first_seen_at`/`last_seen_at`, но не полную историю снимков.
- JSON и PostgreSQL не образуют общую транзакцию: `CompositeOrderSink` сначала пишет JSON, затем PostgreSQL. При ошибке PostgreSQL JSON-снимок остаётся записанным, а опрос помечается ошибкой до следующего тика.
- При `EnablePostgres = true` недоступная на старте база останавливает запуск на этапе инициализации схемы. После успешного старта ошибки записи логируются и не завершают процесс.
- `NoProxyProvider` пока не влияет на HTTP-соединения.
- Справочник способов оплаты синхронизируется раз в сутки по UTC. Неизвестный код до появления `raw_name` сохраняется как технический `{EXCHANGE}_{RAW_CODE}` с `is_mapped = false`; после синхронизации название без синонима превращается в `UPPER_SNAKE_CASE` и остаётся `is_mapped = false`, а синонимы из списка выше становятся `is_mapped = true`.
- Публичные веб-эндпоинты бирж могут изменить формат ответа, потребовать новые заголовки или cookies; контракт каждого API локализован в его коллекторе и DTO в `P2Pulse.Collectors`.
