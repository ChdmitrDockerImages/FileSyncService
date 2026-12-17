# FileSyncService

A lightweight mirroring HTTP/HTTPS server built with .NET 10 that provides three functions:

1. **Static file server** - serves files from three directories (`/public/`, `/private/`, `/mirror/`)
2. **Cron-based file sync** - downloads files from the internet into the `mirror` directory according to a schedule
3. **Web dashboard** - an HTML page with synchronization status (`/`, `/meta.json`)

## Architecture

```
FileSyncService
├── HTTP/HTTPS server (Kestrel, port from config.yml)
│   ├── /public/      — public directory (no authentication, directory browsing)
│   ├── /private/     — private directory (Basic Auth, directory browsing)
│   ├── /mirror/      — mirror directory (no authentication, directory browsing)
│   ├── /             — dashboard (Static/index.html)
│   ├── /meta.json    — JSON with paths and the last synchronization status
│   └── /sync/now     — manual sync trigger (localhost only, POST)
├── FileSyncTask (BackgroundService)
│   └── Cron schedule → downloads files from config into data/mirror/
└── File logger (built-in, size-based rotation)
```

## Quick Start

### Without Docker (local)

```bash
# 1. Generate a certificate (if needed)
./gen_cert.sh

# 2. Build
cd src && dotnet build

# 3. Run (from src/ so config.yml is alongside the executable)
cd ../src && dotnet run -- --sync-at-start
```

The server listens on port `8080`: HTTPS is used if certificates are specified in the `http` section; otherwise, it uses HTTP.

### With Docker

```bash
# 1. Generate a certificate
./gen_cert.sh

# 2. Build and start
./docker_run.sh
```

The container starts on port `8080`, with data stored in `docker/data/`.

## Configuration

The `config.yml` file is used (by default, it is searched for in the working directory).

```yaml
config:
  log:
    path: log/filesync.log        # Path to the log file
    rotation:
      max_size_mb: 10             # Rotate after exceeding this size
      max_files: 5                # Number of files to keep
  auth:
    - username: admin
      password: admin             # Or env.VAR_NAME for environment substitution
  http:
    port: 8080
    cert_path_public: cert/server.crt   # Optional: without cert_path_* the server uses HTTP
    cert_path_private: cert/server.key
  sync:
    schedule:
      - "0 * * * * *"             # Cron (6 fields, with seconds)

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

### Environment Variables

An `env.VAR_NAME` value in the `username` or `password` fields is replaced with the value of the corresponding environment variable:

```yaml
auth:
  - username: env.FS_USERNAME
    password: env.FS_PASSWORD
```

```bash
FS_USERNAME=myadmin FS_PASSWORD=secret dotnet run
```

### Cron Schedule

Format: 6 fields (seconds, minutes, hours, day, month, day of week).

| Example         | Value              |
|-----------------|--------------------|
| `0 * * * * *`   | Every minute       |
| `0 0 4 * * *`   | Every day at 04:00 |
| `0 0 */6 * * *` | Every 6 hours      |
| `0 0 1 1 * *`   | On the first day of each month |

## Commands

| Flag             | Action                                  |
|------------------|-----------------------------------------|
| `--sync-at-start` / `-s` | Run sync immediately when starting |

## API

| Method | Path         | Authorization | Description                         |
|--------|--------------|---------------|-------------------------------------|
| GET    | `/`          | -             | Dashboard (HTML)                    |
| GET    | `/meta.json` | -             | JSON: paths and sync status         |
| POST   | `/sync/now`  | localhost     | Run sync immediately                |
| GET    | `/public/`   | -             | Files from the public directory     |
| GET    | `/private/`  | Basic Auth    | Files from the private directory    |
| GET    | `/mirror/`   | -             | Mirrored files                      |

### Example `/meta.json` Response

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

## Directory Structure

```
.
├── src/                    # Source code
│   ├── Program.cs          # Entry point, DI, middleware pipeline
│   ├── FileSyncConfig.cs   # Configuration model (YAML)
│   ├── config.yml          # Configuration template
│   ├── Tasks/FileSyncTask.cs        # BackgroundService + cron + HTTP sync
│   ├── Middlewares/AuthMiddleware.cs           # Basic Auth for /private
│   ├── Middlewares/RequestLoggingMiddleware.cs # Request logging
│   ├── Extensions/FileLoggerExtensions.cs      # File logger + rotation
│   ├── Extensions/FileServerExtensions.cs      # Static file mapping
│   └── Static/index.html   # Dashboard
├── build/                  # Build output (dotnet build)
├── docker/                 # Docker runtime data (data/, log/)
├── cert/                   # Certificates (gen_cert.sh)
├── data/                   # Files (public/, private/, mirror/)
├── log/                    # Logs
├── dockerfile              # Dockerfile (multi-stage, musl, single-file)
├── docker_run.sh           # Quick Docker start
├── docker_config.yml       # Docker configuration
├── gen_cert.sh             # Self-signed certificate generation
├── tests/                  # Unit tests (xUnit)
│   └── FileSyncService.Tests/
│       ├── ConfigTests.cs
│       ├── AuthMiddlewareTests.cs
│       ├── FileSyncTaskTests.cs
│       ├── FileLoggerExtensionsTests.cs
│       ├── FileServerExtensionsTests.cs
│       └── RequestLoggingMiddlewareTests.cs
└── .github/workflows/      # CI: Docker build + release on tag
```

## Security

- **TLS** - required; a self-signed certificate is used by default
- **Basic Auth** - only for `/private/`; all other paths are public
- **`/sync/now`** - only from loopback addresses (localhost)
- **Docker** - the container runs as a non-root user (UID 431)

> ⚠️ A self-signed certificate is suitable for a local network. For external access, use a valid certificate (for example, Let's Encrypt or ACME).

## Tests

```bash
cd tests/FileSyncService.Tests
dotnet test
```

| File | Coverage |
|------|----------|
| `ConfigTests.cs` | YAML deserialization, default values, multiple entries |
| `AuthMiddlewareTests.cs` | Basic Auth: valid/invalid/malformed credentials, case insensitivity, non-private paths |
| `FileSyncTaskTests.cs` | SyncAll status transitions, cron parsing, LastStatus, cancellation |
| `FileLoggerExtensionsTests.cs` | File logging, rotation, log levels |
| `FileServerExtensionsTests.cs` | NormalizePath: empty, absolute, relative, parent-directory traversal |
| `RequestLoggingMiddlewareTests.cs` | Exception handling, header parsing |

## CI/CD

A single workflow, `.github/workflows/ci.yml` (jobs: `test` and `build-and-push`).

#### On every push (all branches)

1. Build (`dotnet build -c Release`)
2. Tests (`dotnet test -c Release`)
3. Upload test results as an artifact

#### On push of tag `X.Y.Z`

1. **test** - build + tests (gate)
2. **build-and-push** - Docker build → push to Docker Hub (`chdmitr/filesyncservice`, tags: version + `latest`)
3. **GitHub Release** - automatically created (description from the tag message + `docker pull` command)

## Build

```bash
# Local
cd src && dotnet build

# Docker image
docker build -t filesync_service .

# CI/CD - tag in X.Y.Z format triggers:
#   1. Docker build
#   2. Push to Docker Hub (chdmitr/filesyncservice)
#   3. GitHub Release creation
```

## License

MIT
