# P2Pulse — MVP v0.1

Локальный консольный Worker Service на .NET 10 / C# 14, который раз в минуту получает публичный P2P-стакан Bybit, приводит объявления к единой модели `P2POrder` и сохраняет снимок в JSON.

Версия MVP намеренно небольшая: один процесс, один или несколько таргетов, без базы данных, API-ключей и браузерной автоматизации.

## Быстрый старт

Нужен .NET SDK 10.0.1xx или новее с поддержкой C# 14 и доступ к `api2.bybit.com`.

```powershell
dotnet --version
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

Первый опрос выполняется сразу. Следующие — через `PeriodicTimer` с интервалом из конфигурации и случайным смещением от −3 до −1 или от +1 до +3 секунд. Остановка — `Ctrl+C`.

Проверка результата в PowerShell:

```powershell
Get-Content .\output\latest.json -Raw
```

`dotnet run` задаёт рабочей директорией корень репозитория, поэтому `Output.Directory = "output"` указывает на `./output` в корне. При запуске опубликованной DLL из другой директории относительный путь будет отсчитываться от неё.

### Что показывает живой Bybit сейчас

На 25.12.2026 UTC публичный Bybit P2P для `USDT/RUB` в сторону `0` отвечал HTTP 200 и `items: []`. Это не ошибка приложения: пустой стакан — валидный снимок. Конфигурация по умолчанию оставлена на `USDT/RUB`, как требуется в MVP.

Для проверки на непустом стакане можно временно переопределить пару и включить файлы с таймстемпом:

```powershell
$env:Targets__0__CurrencyId = 'EUR'
$env:Output__Mode = 'Timestamped'
dotnet run --project src/P2Pulse.Worker --configuration Release -- --once
Remove-Item Env:Targets__0__CurrencyId, Env:Output__Mode
```

На той же живой проверке `USDT/EUR` вернул HTTP 200, 10 объявлений и `bestPrice = 1.120`, а снимок был сохранён как `output/bybit_usdt_eur_<timestamp>.json`. Значения на бирже меняются, поэтому это ориентир, а не фиксированный результат.

Пример снимка:

```json
{
  "exchange": "Bybit",
  "tokenId": "USDT",
  "currencyId": "EUR",
  "side": "0",
  "collectedAt": "2026-12-25T11:03:21.2794875+00:00",
  "bestPrice": 1.120,
  "orderCount": 10,
  "orders": [
    {
      "id": "2125554446552862720",
      "merchantName": "Bhagya",
      "price": 1.120,
      "availableQuantity": 19176.6632,
      "minAmount": 50.000,
      "maxAmount": 250.000,
      "paymentMethodIds": ["65"],
      "tradeCount": 15,
      "completionRate": 100
    }
  ]
}
```

## Структура решения

```text
P2Pulse.slnx
Directory.Build.props            LangVersion 14.0, Nullable, TreatWarningsAsErrors
global.json                      .NET SDK 10.0.100+, rollForward latestMajor
src/
  P2Pulse.Core/                  модели, интерфейсы, NoProxyProvider, JSON-конвертер стороны
  P2Pulse.Collectors/            BybitP2PCollector, DTO и маппинг ответа Bybit
  P2Pulse.Infrastructure/        HTTP-фабрика и JsonFileOrderSink
  P2Pulse.Worker/                Program, BackgroundService, расписание, конфигурация
tests/
  P2Pulse.Tests/                 xUnit-тесты
docs/
  SCAFFOLDING.md                 команды dotnet для создания каркаса с нуля
output/                          создаётся приложением, не коммитится
```

Зависимости направлены внутрь: `Core` не ссылается ни на один проект, `Collectors` и `Infrastructure` зависят только от `Core`, а `Worker` собирает всё вместе. Конкретные биржи и файловое хранилище не известны ядру.

## Конфигурация

Рабочая конфигурация — [appsettings.json](src/P2Pulse.Worker/appsettings.json). Она копируется в каталог сборки. Структура корня:

| Секция | Поля | Назначение |
| --- | --- | --- |
| `Exchanges` | `Name`, `Enabled`, `BaseUrl`, `Endpoint`, `PollingIntervalSeconds`, `DefaultHeaders` | Площадка и её HTTP-профиль. `Name` связывает запись с коллектором. |
| `Targets` | `Exchange`, `TokenId`, `CurrencyId`, `Side`, `PageSize` | Что и в какую сторону опрашивать. `Side`: `"0"` — Buy, `"1"` — Sell. |
| `Output` | `Directory`, `Mode`, `LatestFileName` | `LatestOnly` перезаписывает `latest.json`; `Timestamped` создаёт `bybit_<pair>_<timestamp>.json`. |

Ограничения валидатора: `PollingIntervalSeconds` от 4 до 86400 (нижняя граница нужна, чтобы отрицательный джиттер не сделал интервал неположительным), `PageSize` от 1 до 300. `LatestOnly` допускает только один активный таргет; для нескольких таргетов используйте `Timestamped`. Дублирующиеся имена бирж, ссылки на выключенную биржу и небезопасное `LatestFileName` отклоняются до первого запроса.

Чтобы опрашивать обе стороны стакана, добавьте второй объект в `Targets` с `"Side": "1"` и переключите `Output.Mode` в `"Timestamped"`. Файлы с таймстемпом называются в UTC, например `bybit_usdt_eur_20261225T110321279Z.json`. При совпадении миллисекунды второй файл получает суффикс `_2`, первый не перезаписывается. Запись всегда идёт через временный файл в той же директории, поэтому читатель не увидит недописанный JSON.

Любое значение можно переопределить переменной окружения или аргументом командной строки, например `Exchanges__0__PollingIntervalSeconds=30` или `--Output:Mode Timestamped`.

## Как устроен опрос

1. `P2PulseWorker` получает активные таргеты через `P2PulsePoller`, запускает отдельный цикл на каждый таргет и сразу делает первый запрос.
2. Целевой интервал следующего запроса — `PollingIntervalSeconds + jitter` от начала предыдущего запроса. Смещение выбирается `RandomPollingJitter` из `{−3, −2, −1, +1, +2, +3}` секунд, а оставшееся после ответа время выдерживается через `PeriodicTimer`.
3. `BybitP2PCollector` отправляет POST через именованный клиент `IHttpClientFactory`, разбирает `result.items` и возвращает `P2POrder[]` вместе с HTTP-статусом.
4. `P2PulsePoller` формирует `OrderBookSnapshot`, передаёт его в `IOrderSink` и пишет в `ILogger` строку с временем начала запроса, HTTP-статусом, числом объявлений, лучшей ценой и путём к файлу.
5. Ошибки HTTP, API-кода, разбора или записи файла перехватываются в `P2PulsePoller`, логируются и не завершают процесс. Следующий тик продолжает работу. Некорректный ответ не сохраняется частично.

Пример строки лога:

```text
Poll 2026-12-25T11:03:20.696Z Bybit USDT/EUR side=0: HTTP 200, orders=10, bestPrice=1.12, saved=C:\repos\p2pulse\output\bybit_usdt_eur_20261225T110321279Z.json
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

16 тестов покрывают тело POST-запроса и маппинг живого формата Bybit, ошибки HTTP/API/данных, оба режима `JsonFileOrderSink`, атомарную перезапись и коллизии имён, привязку реального `appsettings.json`, валидатор конфигурации, джиттер, регистрацию коллектора сканированием, заголовки именованного клиента и параметры `SocketsHttpHandler`. Живые запросы выполняются отдельно и в автоматические тесты не входят.

## Команды создания каркаса

Полный список команд `dotnet new` / `dotnet sln` / `dotnet add` для пустой папки — в [docs/SCAFFOLDING.md](docs/SCAFFOLDING.md).

## Ограничения MVP

- Загружается только первая страница `PageSize` объявлений; пагинации и дедупликации между циклами нет.
- Нет повторов при ошибке и очереди: следующий запрос будет только по расписанию.
- Состояние не переживает перезапуск; `latest.json` — просто последний успешно сохранённый снимок.
- `NoProxyProvider` пока не влияет на HTTP-соединения.
- Публичный веб-эндпоинт Bybit может изменить формат ответа или потребовать дополнительные заголовки; контракт вынесен в `BybitP2PCollector` и DTO, поэтому изменение локализовано в `P2Pulse.Collectors`.
