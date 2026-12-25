# P2Pulse — MVP v0.1

Локальный консольный Worker Service на .NET 10 / C# 14, который по расписанию получает публичный P2P-стакан Bybit для `USDT/VND` (покупка и продажа), приводит объявления к единой модели `P2POrder` и сохраняет их в JSON-файлы и PostgreSQL.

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

Чтобы забрать JSON-файлы из volume на хост: `docker compose cp worker:/app/output/. .\output\`. На Windows helper [scripts/docker-up.ps1](scripts/docker-up.ps1) сам запускает Docker Desktop, ждёт движок, собирает образы, поднимает стек и печатает логи.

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

Первый опрос выполняется сразу. Следующие — через `PeriodicTimer` с интервалом из конфигурации (сейчас 10 секунд) и случайным смещением от −3 до −1 или от +1 до +3 секунд. Остановка — `Ctrl+C`.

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
| Fallback-кластер P2Pulse без Docker на Windows | `5434` | Создаётся `scripts/local-start.ps1` в `.local/postgres-data` |

Host-запуск worker использует `localhost:5433` из `appsettings.json`. Контейнерный worker получает строку подключения через переменную окружения и ходит в сервис `postgres` по внутреннему порту `5432`. Поэтому проектный PostgreSQL не конфликтует с уже установленным PostgreSQL на `5432`.

Если Docker ещё недоступен, на этой Windows-машине можно поднять постоянный fallback-кластер из установленных бинарников PostgreSQL 18:

```powershell
.\scripts\local-start.ps1
Get-Content .local\logs\worker.log -Tail 30 -Wait
.\scripts\local-stop.ps1
```

Скрипт инициализирует кластер в `.local/postgres-data` на `127.0.0.1:5434`, собирает worker, запускает его в фоне с переопределённой строкой подключения и пишет логи в `.local/logs`. Это локальный запасной вариант; на VPS используется Compose.

### Текущая конфигурация и живой Bybit

В [appsettings.json](src/P2Pulse.Worker/appsettings.json) включены два таргета Bybit для `USDT/VND`:

- `Side: "0"` — **Buy**, покупка;
- `Side: "1"` — **Sell**, продажа.

Опрос идёт с `PollingIntervalSeconds = 10` и джиттером ±1–3 секунды. Оба таргета активны, поэтому `Output.Mode = "Timestamped"`: каждый успешный опрос создаёт отдельный файл `output/bybit_usdt_vnd_<UTC timestamp>.json`, а сторона стакана указана внутри файла в поле `side`. При совпадении миллисекунды второй файл получает суффикс `_2`.

Живая проверка 25.12.2026 в 14:06 UTC:

| Сторона | `side` | HTTP | Объявлений в снимке | `bestPrice` |
| --- | --- | --- | --- | --- |
| Buy — покупка | `"0"` | 200 | 10 | 26 305 VND (максимум среди Buy) |
| Sell — продажа | `"1"` | 200 | 10 | 26 330 VND (минимум среди Sell) |

Bybit отдаёт больше объявлений, чем помещается в один запрос (при первой проверке — 168 для Buy и 93 для Sell); приложение загружает первую страницу `PageSize = 10`. Цены на бирже меняются, поэтому таблица — ориентир, а не фиксированный результат.

Пример снимка Buy:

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
      "completionRate": 96
    }
  ]
}
```

## Структура решения

```text
P2Pulse.slnx
Directory.Build.props            LangVersion 14.0, Nullable, TreatWarningsAsErrors
global.json                      .NET SDK 10.0.100+, rollForward latestMajor
docker-compose.yml               PostgreSQL 17 для локального запуска
src/
  P2Pulse.Core/                  модели, интерфейсы, NoProxyProvider, JSON-конвертер стороны
  P2Pulse.Collectors/            BybitP2PCollector, DTO и маппинг ответа Bybit
  P2Pulse.Infrastructure/        HTTP-фабрика, JsonFileOrderSink, PostgresOrderSink, CompositeOrderSink
  P2Pulse.Worker/                Program, BackgroundService, расписание, конфигурация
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
| `Output` | `Directory`, `Mode`, `LatestFileName`, `EnableJsonFile`, `EnablePostgres` | `LatestOnly` перезаписывает `latest.json`; `Timestamped` создаёт `bybit_<pair>_<timestamp>.json`. Два флага независимо включают JSON-приёмник и PostgreSQL. |

Ограничения валидатора: `PollingIntervalSeconds` от 4 до 86400 (нижняя граница нужна, чтобы отрицательный джиттер не сделал интервал неположительным), `PageSize` от 1 до 300. `LatestOnly` допускает только один активный таргет; для нескольких таргетов, как в текущей конфигурации с Buy и Sell, используется `Timestamped`. Дублирующиеся имена бирж, ссылки на выключенную биржу и небезопасное `LatestFileName` отклоняются до первого запроса.

Текущие файлы обеих сторон: `bybit_usdt_vnd_20261225T140620230Z.json` (Buy) и `bybit_usdt_vnd_20261225T140620697Z.json` (Sell). Запись всегда идёт через временный файл в той же директории, поэтому читатель не увидит недописанный JSON. Для одной стороны можно вернуться к `LatestOnly` и перезаписываемому `latest.json`.

`EnableJsonFile` включает `JsonFileOrderSink`, `EnablePostgres` — `PostgresOrderSink`. Если включены оба (как в текущем `appsettings.json`), `IOrderSink` разрешается в `CompositeOrderSink`, который последовательно вызывает JSON-приёмник, затем PostgreSQL. Если включён один флаг, используется только соответствующий sink; если оба выключены, валидатор не даст запустить приложение. При `EnablePostgres = true` без непустой строки `ConnectionStrings:Postgres` запуск завершается ошибкой с понятным сообщением.

Любое значение можно переопределить переменной окружения или аргументом командной строки, например `Exchanges__0__PollingIntervalSeconds=30`, `Output__EnablePostgres=false` или `--Output:Mode Timestamped`. Строка подключения для host-запуска: `ConnectionStrings__Postgres="Host=localhost;Port=5433;Database=p2pulse;Username=p2pulse;Password=p2pulse"`.

## PostgreSQL

Стек: **Npgsql 10.0.4** и **Dapper 2.1.100**. `NpgsqlDataSource` держит пул соединений, Dapper выполняет параметризованный SQL без change tracker и лишних сущностей EF Core. Для текущего объёма это проще и прозрачнее; upsert идёт одним набором строк, а не отдельным запросом на каждый ордер.

### Схема и автоинициализация

Встроенный SQL-скрипт [init.sql](src/P2Pulse.Infrastructure/Postgres/Sql/init.sql) создаёт таблицу `active_orders` со всеми требуемыми колонками, включая `id uuid PRIMARY KEY DEFAULT gen_random_uuid()`, `payment_methods jsonb`, `completion_rate numeric(5, 2)`, `first_seen_at timestamptz` и `last_seen_at timestamptz`. Также создаются:

- уникальный индекс `ux_exchange_order` по `(exchange, external_order_id)`;
- частичный индекс `ix_active_orders_book_active` по `(exchange, token_id, currency_id, side) WHERE is_active` для деактивации и выборок активной книги.

При `Output.EnablePostgres = true` hosted service `PostgresInitializationService` вызывает `PostgresSchemaInitializer` до старта первого опроса или `--once` цикла. Скрипт идемпотентен (`CREATE ... IF NOT EXISTS`), поэтому ручные миграции и `psql` для первого запуска не нужны. Если база недоступна на старте, приложение завершает запуск с ошибкой инициализации — это единственный обязательный шаг перед опросом. При `EnablePostgres = false` ни подключение, ни инициализация не выполняются.

[docker-compose.yml](docker-compose.yml) поднимает два сервиса. `postgres` использует `postgres:17-alpine`, базу/пользователя `p2pulse`, пароль из `POSTGRES_PASSWORD` (по умолчанию `p2pulse`), проброс `${POSTGRES_PORT:-5433}:5432` и volume `p2pulse_postgres_data`. `worker` собирается из [Dockerfile](Dockerfile), стартует только после healthy-статуса PostgreSQL, получает `ConnectionStrings__Postgres` с адресом `postgres:5432` и пишет JSON в volume `p2pulse_output`. Для обоих сервисов включены `restart: unless-stopped` и ротация Docker-логов.

Пример переменных — [.env.example](.env.example). Учётные данные в `appsettings.json` и compose предназначены только для локальной разработки; на VPS смените `POSTGRES_PASSWORD`, не публикуйте порт PostgreSQL наружу без необходимости и задайте секреты через `.env` или окружение. Для стандартного `5432` на хосте установите `POSTGRES_PORT=5432` и при необходимости переопределите `ConnectionStrings__Postgres` для host-запуска.

### Upsert, деактивация и транзакция

`PostgresOrderSink.SaveAsync` получает тот же `OrderBookSnapshot`, что и `JsonFileOrderSink`:

1. Открывает соединение из `NpgsqlDataSource` и транзакцию.
2. Передаёт все ордера снимка одним JSON-параметром в `jsonb_to_recordset` и выполняет один `INSERT ... ON CONFLICT (exchange, external_order_id) DO UPDATE`. Для существующей строки обновляются `merchant_id`, `merchant_name`, `token_id`, `currency_id`, `side`, `price`, `available_amount`, `min_limit`, `max_limit`, `payment_methods`, `orders_count`, `completion_rate`, `is_active = true` и `last_seen_at = NOW()`. `first_seen_at` в `DO UPDATE` не входит и сохраняется.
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
4. `P2PulsePoller` формирует `OrderBookSnapshot`, передаёт его в `IOrderSink` и пишет в `ILogger` строку с временем начала запроса, HTTP-статусом, числом объявлений, лучшей ценой и путём к файлу.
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

1. Создайте в `P2Pulse.Collectors` новый публичный класс, реализующий `IP2PCollector`. Например, `OkxP2PCollector` со свойством `ExchangeName => "OKX"`. Конструктор может принимать `IHttpClientFactory`, `ILogger<T>` и другие сервисы DI. Получите клиент через `httpClientFactory.CreateClient(P2PulseHttpClients.ForExchange(exchange.Name))` — он уже настроен заголовками и обработчиком из конфигурации.
2. В `CollectAsync` выполните запрос к API новой биржи и верните `P2PCollectionResult` с `HttpStatusCode` и `IReadOnlyList<P2POrder>`.
3. Добавьте объект в `Exchanges` (с нужными `BaseUrl`, `Endpoint`, `DefaultHeaders`) и таргет в `Targets`.

`AddP2PCollectors()` сканирует сборку `P2Pulse.Collectors` и автоматически регистрирует все публичные неабстрактные реализации `IP2PCollector`. Регистрировать класс в `Program.cs`, менять `Core` или `P2PulseWorker` не нужно.

### Прокси

`IProxyProvider` и заглушка `NoProxyProvider` уже есть в `Core` и зарегистрированы в DI. Сейчас заглушка всегда возвращает `null`; `SocketsHttpHandler` создаётся без прокси. Будущий пул можно подключить в `P2Pulse.Infrastructure`, заменив регистрацию `IProxyProvider` и настроив `SocketsHttpHandler.Proxy` для именованных клиентов.

## Тесты

```powershell
dotnet test P2Pulse.slnx --configuration Release
```

21 тест покрывает тело POST-запроса и маппинг живого формата Bybit, ошибки HTTP/API/данных, оба режима `JsonFileOrderSink`, атомарную перезапись и коллизии имён, `CompositeOrderSink`, независимую регистрацию JSON/PostgreSQL sink-ов, привязку реального `appsettings.json`, валидатор конфигурации, джиттер, регистрацию коллектора сканированием, заголовки именованного клиента и параметры `SocketsHttpHandler`. Автоматические тесты не требуют Docker или базы данных; SQL-сценарий PostgreSQL дополнительно проверен на живом PostgreSQL 18.6 (результаты выше).

## Команды создания каркаса

Полный список команд `dotnet new` / `dotnet sln` / `dotnet add` для пустой папки — в [docs/SCAFFOLDING.md](docs/SCAFFOLDING.md).

## Ограничения MVP

- Загружается только первая страница `PageSize` объявлений; пагинации и дедупликации между циклами нет.
- Нет повторов при ошибке и очереди: следующий запрос будет только по расписанию.
- JSON-файлы не ротируются и не удаляются автоматически. PostgreSQL хранит текущее состояние объявлений и `first_seen_at`/`last_seen_at`, но не полную историю снимков.
- JSON и PostgreSQL не образуют общую транзакцию: `CompositeOrderSink` сначала пишет JSON, затем PostgreSQL. При ошибке PostgreSQL JSON-снимок остаётся записанным, а опрос помечается ошибкой до следующего тика.
- При `EnablePostgres = true` недоступная на старте база останавливает запуск на этапе инициализации схемы. После успешного старта ошибки записи логируются и не завершают процесс.
- `NoProxyProvider` пока не влияет на HTTP-соединения.
- Публичный веб-эндпоинт Bybit может изменить формат ответа или потребовать дополнительные заголовки; контракт вынесен в `BybitP2PCollector` и DTO, поэтому изменение локализовано в `P2Pulse.Collectors`.
