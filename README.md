# Verso

A self-hosted book library inventory. See [docs/SPEC.md](docs/SPEC.md) for the full specification and
[CLAUDE.md](CLAUDE.md) for the working rules.

**Status:** slice (a), backend skeleton. The React client (`client/`) is not scaffolded yet.

## Prerequisites
- .NET 10 SDK
- Node.js 22 LTS and npm (for the client, once it exists)
- Docker with Compose

## Configuration
Copy `.env.example` to `.env` and fill it in. The app fails at startup, naming every missing variable, if
a required one is absent. `.env` is git-ignored.

| Variable | Required | Purpose |
|---|---|---|
| `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` | Yes (unless `DATABASE_CONNECTION` is set) | Postgres container and connection |
| `POSTGRES_HOST`, `POSTGRES_PORT` | No (default `localhost`, `5432`; Compose sets `db`) | Where the app finds Postgres |
| `DATABASE_CONNECTION` | No | Full connection string override |
| `ADMIN_EMAIL`, `ADMIN_INITIAL_PASSWORD` | First run | Bootstrap admin |
| `APP_BASE_URL` | Yes | Used to build invitation links |
| `OPENLIBRARY_USER_AGENT` | Yes | Descriptive user agent with contact info |
| `GOOGLE_BOOKS_API_KEY` | No | Enables the fallback provider |
| `COVERS_PATH` | No (default `/data/covers`) | Cover storage directory |

## Local development
```bash
docker compose up db                      # Postgres on localhost:5432
dotnet watch --project src/Verso.Api      # API on the URL in launchSettings.json
# client: cd client && npm run dev        # once the client exists; Vite proxies /api to the API
```

## Run the full stack
```bash
docker compose up --build                 # app on http://localhost:8080, health at /healthz
```

## Tests
```bash
dotnet build
dotnet test
```
