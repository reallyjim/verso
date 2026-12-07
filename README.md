# Verso

A self-hosted book library inventory. See [docs/SPEC.md](docs/SPEC.md) for the full specification and
[CLAUDE.md](CLAUDE.md) for the working rules.

**Status:** slices (a) and (b) complete: skeletons, configuration, health check, the SPA served by the API,
and the Postgres schema with migrations. No sign-in or book screens yet.

## Prerequisites
- .NET 10 SDK
- Node.js 22 LTS or newer, and npm
- Docker with Compose

## Configuration
Copy `.env.example` to `.env` and fill it in. The app fails at startup, naming every missing variable, if
a required one is absent. `.env` is git-ignored.

| Variable | Required | Purpose |
|---|---|---|
| `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` | Yes (unless `DATABASE_CONNECTION` is set) | Postgres connection |
| `POSTGRES_HOST`, `POSTGRES_PORT` | No (default `localhost`, `5432`; `.env.example` uses `192.168.1.76`) | Where the app finds Postgres |
| `DATABASE_CONNECTION` | No | Full connection string override |
| `ADMIN_EMAIL`, `ADMIN_INITIAL_PASSWORD` | First run | Bootstrap admin |
| `APP_BASE_URL` | Yes | Used to build invitation links |
| `OPENLIBRARY_USER_AGENT` | Yes | Descriptive user agent with contact info |
| `GOOGLE_BOOKS_API_KEY` | No | Enables the fallback provider |
| `COVERS_PATH` | No (default `/data/covers`) | Cover storage directory |

## Database
Verso uses an existing Postgres server (`192.168.1.76:5432`, database `verso`, user `verso_app`); Compose
does not run one. The `verso_app` role must be able to create tables in the database (migrations run at
startup in Development) and the `pg_trgm` extension must be installable by it or pre-created by a superuser:
`CREATE EXTENSION IF NOT EXISTS pg_trgm;`

### Migrations
The schema is managed by EF Core migrations in `src/Verso.Infrastructure/Persistence/Migrations`. Applying
them is safe to repeat: already-applied migrations are skipped.

- **Development** (`dotnet watch`): applied automatically at startup, against the database in your `.env`.
- **Docker Compose**: the one-off `migrate` service applies them; `app` starts only after it succeeds.
- **By hand**: `dotnet src/Verso.Api/bin/Debug/net10.0/Verso.Api.dll migrate`, or
  `docker compose run --rm migrate`.

On a brand-new database the first run logs a failed `SELECT ... FROM __ef_migrations_history`. That is
EF Core checking for its history table before creating it, and can be ignored.

To change the schema, edit the domain and EF configuration, then add a migration (never edit one that has
been applied):

```bash
dotnet tool restore                       # once: installs the pinned dotnet-ef
dotnet ef migrations add <Name> -p src/Verso.Infrastructure -s src/Verso.Infrastructure -o Persistence/Migrations
```

A test fails if the model has changed without a migration.

## Local development
Run the API and the Vite dev server side by side, then open http://localhost:5173.

```bash
dotnet watch --project src/Verso.Api      # API on http://localhost:5259 (launchSettings.json, "http" profile)
cd client && npm install && npm run dev   # SPA on http://localhost:5173 with hot reload
```

Vite proxies `/api` and `/healthz` to the API, so the browser sees one origin, as in production. If the
API runs elsewhere, set `VERSO_API_URL` before `npm run dev`.

### Client layout
`client/` is a React + strict TypeScript app built with Vite, styled with Tailwind CSS and shadcn/ui. The
folders follow docs/SPEC.md 12.2: `src/app` (providers, route table), `src/routes` (one component per
page), `src/features`, `src/components/ui` (shadcn, added with `npx shadcn@latest add <name>`),
`src/components/shared`, `src/api`, `src/lib` and `src/styles` (theme CSS variables, light and dark).
`docs/learning-react.md` explains each React concept as it is introduced.

### API client
The typed API client will be generated from the API's OpenAPI document once the first `/api` endpoints exist
(slice c); the command to regenerate it will be documented here.

## Run the full stack
```bash
docker compose up --build                 # app on http://localhost:8080, health at /healthz
```

## Tests
```bash
dotnet build
dotnet test                               # backend unit and integration tests (needs Docker running:
                                          # Testcontainers starts a throwaway postgres:17 container)

cd client
npm run lint                              # ESLint (React hooks and Compiler rules are errors)
npm run typecheck                         # tsc in strict mode
npm test                                  # Vitest + React Testing Library + MSW
npm run format:check                      # Prettier
```

End-to-end tests (Playwright) run against a running app, `docker compose up` on http://localhost:8080
by default:

```bash
cd client
npx playwright install chromium           # once
npm run e2e                               # or: E2E_BASE_URL=http://localhost:5173 npm run e2e
```
