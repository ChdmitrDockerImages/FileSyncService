# FileSyncService

Лёгкий зеркалирующий HTTP/HTTPS-сервер на .NET 10 с тремя функциями:

1. **Static file server** — отдаёт файлы из трёх каталогов (`/public/`, `/private/`, `/mirror/`)
2. **Cron-based file sync** — по расписанию скачивает файлы из интернета в каталог `mirror`
3. **Web dashboard** — HTML-страница со статусом синхронизации (`/`, `/meta.json`)

## Архитектура

```
FileSyncService
├── HTTP/HTTPS server (Kestrel, порт из config.yml)
│   ├── /public/      — открытый каталог (без авторизации, directory browsing)
│   ├── /private/     — закрытый каталог (Basic Auth, directory browsing)
│   ├── /mirror/      — каталог зеркал (без авторизации, directory browsing)
│   ├── /             — dashboard (Static/index.html)
│   ├── /meta.json    — JSON с путями и статусом последней синхронизации
│   └── /sync/now     — ручной запуск sync (только с localhost, POST)
├── FileSyncTask (BackgroundService)
│   └── Cron-расписание → скачивает файлы из config → data/mirror/
└── File logger (встроенный, ротация по размеру)
```

## Быстрый старт

### Без Docker (локально)

```bash
# 1. Сгенерировать сертификат (если ещё нет)
./gen_cert.sh

# 2. Собрать
cd src && dotnet build

# 3. Запустить (из src/, чтобы config.yml был рядом)
cd ../src && dotnet run -- --sync-at-start
```

Сервер слушает на порту `8080`: HTTPS, если в секции `http` указаны сертификаты, иначе HTTP.

### С Docker

```bash
# 1. Сгенерировать сертификат
./gen_cert.sh

# 2. Собрать и запустить
./docker_run.sh
```

Контейнер поднимается на порту `8080`, данные — в `docker/data/`.

## Конфигурация

Файл `config.yml` (по умолчанию ищется в рабочей директории).

```yaml
config:
  log:
    path: log/filesync.log        # Путь к лог-файлу
    rotation:
      max_size_mb: 10             # Ротация при превышении размера
      max_files: 5                # Сколько файлов хранить
  auth:
    - username: admin
      password: admin             # Или env.VAR_NAME для подстановки из env
  http:
    port: 8080
    cert_path_public: cert/server.crt   # Опционально: без cert_path_* сервер работает по HTTP
    cert_path_private: cert/server.key
  sync:
    schedule:
      - "0 * * * * *"             # Cron (6 полей, с секундами)

files:
  private: data/private/
  public: data/public/
  mirror:
    base_path: data/mirror
    data:
      # category/filename: url
      unblock_lists:
        dnsmasq-nfset.lst: https://raw.githubusercontent.com/...
      lampa:
        online_mod.js: https://nb557.github.io/plugins/online_mod.js
```

### Переменные окружения

Значение `env.VAR_NAME` в полях `username` / `password` подставляется из переменной окружения:

```yaml
auth:
  - username: env.FS_USERNAME
    password: env.FS_PASSWORD
```

```bash
FS_USERNAME=myadmin FS_PASSWORD=secret dotnet run
```

### Cron-расписание

Формат: 6 полей (секунды минута час день месяц день_недели).

| Пример          | Значение              |
|-----------------|-----------------------|
| `0 * * * * *`   | каждую минуту         |
| `0 0 4 * * *`   | каждый день в 04:00   |
| `0 0 */6 * * *` | каждые 6 часов        |
| `0 0 1 1 * *`   | 1-го числа месяца     |

## Команды

| Флаг             | Действие                                  |
|------------------|-------------------------------------------|
| `--sync-at-start` / `-s` | Выполнить sync сразу при старте |

## API

| Метод | Путь         | Авторизация | Описание                          |
|-------|-------------|-------------|-----------------------------------|
| GET   | `/`         | —           | Dashboard (HTML)                  |
| GET   | `/meta.json`| —           | JSON: пути + статус sync          |
| POST  | `/sync/now` | localhost   | Запустить sync немедленно         |
| GET   | `/public/`  | —           | Файлы из public-каталога          |
| GET   | `/private/` | Basic Auth  | Файлы из private-каталога         |
| GET   | `/mirror/`  | —           | Зеркальные файлы                  |

### Пример ответа `/meta.json`

```json
{
  "publicPath": "/app/data/public/",
  "privatePath": "/app/data/private/",
  "mirrorPath": "/app/data/mirror",
  "serverTime": "2026-12-05 14:23:01 +05:00",
  "syncStatus": {
    "lastRun": "2026-12-05T09:00:00Z",
    "nextRun": "2026-12-05T10:00:00Z",
    "duration": "00:00:03.412",
    "updatedFiles": 2,
    "status": "Ok",
    "error": null
  }
}
```

## Каталог и структура

```
.
├── src/                    # Исходники
│   ├── Program.cs          # Точка входа, DI, middleware pipeline
│   ├── FileSyncConfig.cs   # Model конфигурации (YAML)
│   ├── config.yml          # Шаблон конфигурации
│   ├── Tasks/FileSyncTask.cs        # BackgroundService + cron + HTTP sync
│   ├── Middlewares/AuthMiddleware.cs           # Basic Auth для /private
│   ├── Middlewares/RequestLoggingMiddleware.cs # Логи запросов
│   ├── Extensions/FileLoggerExtensions.cs      # Файловый logger + ротация
│   ├── Extensions/FileServerExtensions.cs      # Static files mapping
│   └── Static/index.html   # Dashboard
├── build/                  # Исходники сборки (dotnet build)
├── docker/                 # Runtime-данные для docker (data/, log/)
├── cert/                   # Сертификаты (gen_cert.sh)
├── data/                   # Файлы (public/, private/, mirror/)
├── log/                    # Логи
├── dockerfile              # Dockerfile (multi-stage, musl, single-file)
├── docker_run.sh           # Быстрый запуск docker
├── docker_config.yml       # Конфиг для docker
├── gen_cert.sh             # Генерация self-signed сертификата
├── tests/                  # Unit-тесты (xunit)
│   └── FileSyncService.Tests/
│       ├── ConfigTests.cs
│       ├── AuthMiddlewareTests.cs
│       ├── FileSyncTaskTests.cs
│       ├── FileLoggerExtensionsTests.cs
│       ├── FileServerExtensionsTests.cs
│       └── RequestLoggingMiddlewareTests.cs
└── .github/workflows/      # CI: docker build + release на tag
```

## Безопасность

- **TLS** — обязательный, self-signed сертификат по умолчанию
- **Basic Auth** — только для `/private/`, остальные пути открыты
- **`/sync/now`** — только с loopback-адреса (localhost)
- **Docker** — контейнер работает от не-root пользователя (uid 431)

> ⚠️ Self-signed сертификат подходит для локальной сети. Для внешнего доступа используйте валидный сертификат (Let's Encrypt, ACME и т.д.).

## Тесты

```bash
cd tests/FileSyncService.Tests
dotnet test
```

| Файл | Что покрывает |
|------|---------------|
| `ConfigTests.cs` | YAML deserialization, default values, multiple entries |
| `AuthMiddlewareTests.cs` | Basic Auth: valid/invalid/malformed credentials, case-insensitivity, non-private paths |
| `FileSyncTaskTests.cs` | SyncAll status transitions, cron parsing, LastStatus, cancellation |
| `FileLoggerExtensionsTests.cs` | File logging, rotation, log levels |
| `FileServerExtensionsTests.cs` | NormalizePath: empty, absolute, relative, dot-dot |
| `RequestLoggingMiddlewareTests.cs` | Exception handling, header parsing |

## CI / CD

Единый workflow `.github/workflows/ci.yml` (job'ы `test` и `build-and-push`).

#### На каждый push (все ветки)

1. Build (`dotnet build -c Release`)
2. Tests (`dotnet test -c Release`)
3. Upload test results как артефакт

#### На push тега `X.Y.Z`

1. **test** — build + tests (gate)
2. **build-and-push** — Docker build → push в Docker Hub (`chdmitr/filesyncservice`, теги: версия + `latest`)
3. **GitHub Release** — авто-создание (описание из сообщения тега + команда `docker pull`)

## Сборка

```bash
# Локальная
cd src && dotnet build

# Docker image
docker build -t filesync_service .

# CI/CD — tag в формате X.Y.Z триггерит:
#   1. docker build
#   2. push в Docker Hub (chdmitr/filesyncservice)
#   3. создание GitHub Release
```

## Лицензия

MIT
