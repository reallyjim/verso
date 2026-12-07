# Verso

A self-hosted book library inventory. See [docs/SPEC.md](docs/SPEC.md) for the full specification and
[CLAUDE.md](CLAUDE.md) for the working rules.

**Status:** slices (a) to (i) complete: skeletons, configuration, health check, the SPA served by the API,
the Postgres schema with migrations, sign-in (cookie auth, anti-forgery, admin bootstrap, invitations),
books (the library page, book detail, and adding, editing and deleting books by hand), adding a book by
ISBN lookup (Open Library, with Google Books as an optional fallback), covers (downloaded from the
provider, or your own photo of a copy), search, filters and sort on the library page, with the view
kept in the URL, bulk add with a handheld barcode scanner, and export to JSON or CSV. Admin screens and
hardening come next.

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
| `OPENLIBRARY_BASE_URL` | No | Replaces `https://openlibrary.org/`; only for pointing end-to-end tests at a stub server |
| `OPENLIBRARY_COVERS_BASE_URL` | No | Replaces `https://covers.openlibrary.org/`; likewise only for end-to-end tests |
| `COVERS_PATH` | No (default `/data/covers`) | Cover storage directory |

## Covers
When a lookup adds a book to the catalog, its cover is downloaded once from the provider (Open Library, or
Google Books). On a book's page you can add your own photo of your copy, for example the signed title page;
it is shown instead of the cover. Every picture is decoded and saved again as a plain JPEG (at most 1200
pixels on its longer side), which drops metadata such as a phone's GPS position; uploads must be JPEG, PNG
or WebP and at most 5 MB. Files live in `COVERS_PATH` (the `covers` volume in Docker Compose) under opaque
IDs, and are served at `/api/covers/{id}` to signed-in users. Image handling uses
[SkiaSharp](https://github.com/mono/SkiaSharp) (MIT).

## Bulk add and scanner setup
`/books/bulk` (**Bulk add** in the sidebar) builds a queue from a handheld barcode scanner, typed ISBNs or a
pasted list. Each book is looked up as it arrives (three at a time); **Save** creates the copies with the
session defaults (location, condition, tags, reading status, where and when acquired). The queue and the
defaults are kept in the browser, so a reload does not lose a session; they are removed after saving or
with **Clear session**. Tones tell you the result without looking: two rising beeps for found, one longer
beep for a book you already own, a low buzz for not found or not an ISBN. **Sound on/off** is remembered.

### Scanner setup
Any USB (with its receiver dongle) or Bluetooth handheld scanner works if it acts as a **keyboard**: it
"types" the barcode and presses Enter. No driver, HTTPS or camera permission is needed, so it works on
`http://localhost` and on your home network. An imager (CMOS/CCD) scanner reads glossy jackets and curved
spines better than a basic laser one.

1. **Keyboard mode.** Put the scanner in *HID keyboard* (also called USB HID or "keyboard wedge") mode, not
   serial, SPP or "virtual COM". Most scanners default to it; otherwise scan the *USB HID* or *Bluetooth HID*
   setup barcode in the scanner's manual.
2. **Enter after each scan.** Enable the *CR* or *Enter* suffix (sometimes "Add CR suffix" or "Terminator:
   CR") from the manual's setup barcodes.
3. **EAN-13 on.** Make sure EAN-13 is enabled (it nearly always is). Turning off the 5-digit price add-on
   (*EAN-5* or *supplemental 5*) is optional: Verso drops it either way.
4. **Test it.** Open any text editor and scan a book. You should see 13 digits (starting 978 or 979) and the
   cursor on a new line, or 18 digits if the scanner read the price add-on. No new line means the Enter
   suffix is off; letters or odd characters mean the scanner's keyboard layout differs from your computer's
   (set it to match, e.g. *US keyboard*, from the manual).
5. On **Bulk add**, the cursor is already in the scan field; scan away. Scanning the same book again after a
   second adds a second copy; a double read within a second is ignored.

## Export
**Export** (in the sidebar, or on the library page to keep the current search and filters) downloads your
library as a file named like `verso-export-2026-12-07.json`. From the library page you can choose
**Only the current results**, which exports exactly the books listed there, in the same order.

- **JSON** is the complete export: one document with `exportedAt`, `schemaVersion` (currently 1) and a
  `copies` array; each copy embeds its edition with authors and roles, subjects and where the data came
  from, and its tags. Use it for backups and other programs.
- **CSV** has one row per copy and opens in Excel, Numbers or LibreOffice: UTF-8 with a byte order mark,
  commas, and CRLF line ends. Authors, tags and subjects are joined with `; `; a contributor other than an
  author is shown as `Name (Illustrator)`. Dates are `yyyy-MM-dd`, times ISO 8601 in UTC, and yes/no fields
  `true`/`false`. Text that a spreadsheet would run as a formula (starting with `=`, `+`, `-`, `@` or a tab)
  is written with a leading `'`, so opening an export never runs one; the JSON keeps the text unchanged.

The API is `GET /api/export?fileFormat=Json|Csv` plus the library list's filter and sort parameters. Cover
images are not included (they are referenced by ID); back them up with the `covers` volume.

## Accounts and sign-in
- **First run:** when the database has no users, startup creates an Admin from `ADMIN_EMAIL` and
  `ADMIN_INITIAL_PASSWORD` (at least 12 characters) and stops with a clear error if they are missing. The
  admin must choose a new password at first sign-in. Afterwards the two variables are ignored.
- **Invitations:** Verso is invite-only. An admin creates an invitation with
  `POST /api/admin/invitations` (`{ "email": "...", "role": "Member" }`); the response holds a one-time
  link, valid for 7 days, to send to the person yourself (there is no email delivery). The admin screens
  arrive in slice (j). Inviting the same email again revokes the earlier link.
- **Sessions:** an HttpOnly cookie, sliding 7 days, never longer than 30 days. Passwords lock for 15
  minutes after 5 failed attempts.
- **Anti-forgery:** every POST/PUT/PATCH/DELETE under `/api` needs the `X-XSRF-TOKEN` header, copied from
  the `XSRF-TOKEN` cookie (`GET /api/auth/antiforgery` issues one). The generated client does this for you.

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

Set `COVERS_PATH` in `.env` to a folder you can write (for example `~/verso-data/covers`, written out as a
full path): the default `/data/covers` is meant for the Docker image, and the API refuses to start if it
cannot write to the covers folder.

Vite proxies `/api` and `/healthz` to the API, so the browser sees one origin, as in production. If the
API runs elsewhere, set `VERSO_API_URL` before `npm run dev`.

### Client layout
`client/` is a React + strict TypeScript app built with Vite, styled with Tailwind CSS and shadcn/ui. The
folders follow docs/SPEC.md 12.2: `src/app` (providers, route table), `src/routes` (one component per
page), `src/features`, `src/components/ui` (shadcn, added with `npx shadcn@latest add <name>`),
`src/components/shared`, `src/api`, `src/lib` and `src/styles` (theme CSS variables, light and dark).
`docs/learning-react.md` explains each React concept as it is introduced.

### API client
The client's API types are generated from the API's OpenAPI document; never edit them by hand.
`dotnet build` writes the document to `openapi/verso-api.json`, and then:

```bash
cd client
npm run api:generate                      # rewrites src/api/generated/schema.ts
npm run api:check                         # regenerates and fails if anything changed (use before committing)
```

Commit both files. If a generated type is wrong, fix the endpoint's OpenAPI metadata, not the output.
In Development the live document is also served at `/openapi/v1.json`.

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

The sign-in, book, search, lookup, bulk-add and export tests (`e2e/auth.spec.ts`, `e2e/books.spec.ts`,
`e2e/search.spec.ts`, `e2e/lookup.spec.ts`, `e2e/bulk.spec.ts`, `e2e/export.spec.ts`) change the admin's password and create accounts and books, so they are skipped unless you point them at a
**throwaway** stack with a fresh database (the sign-in tests expect the admin's first sign-in and run first).
The lookup tests must never reach the real Open Library: the stack below replaces it with a static web
server (`verso-e2e-books`) that serves the recorded responses in `tests/fixtures/openlibrary`, and the tests
also need `E2E_STUBBED_LOOKUP=1`:

```bash
docker network create verso-e2e
docker run -d --rm --name verso-e2e-db --network verso-e2e \
  -e POSTGRES_DB=verso -e POSTGRES_USER=verso_app -e POSTGRES_PASSWORD=e2e postgres:17-alpine
docker run -d --rm --name verso-e2e-books --network verso-e2e \
  -v "$PWD/tests/fixtures/openlibrary:/usr/share/nginx/html:ro" nginx:alpine
E2E_ENV="-e POSTGRES_HOST=verso-e2e-db -e POSTGRES_DB=verso -e POSTGRES_USER=verso_app -e POSTGRES_PASSWORD=e2e \
  -e ADMIN_EMAIL=admin@e2e.test -e ADMIN_INITIAL_PASSWORD=e2e-initial-pass-1 \
  -e APP_BASE_URL=http://localhost:18080 -e OPENLIBRARY_USER_AGENT=Verso-e2e/1.0 \
  -e OPENLIBRARY_BASE_URL=http://verso-e2e-books -e OPENLIBRARY_COVERS_BASE_URL=http://verso-e2e-books/covers/"
docker build -t verso .
docker run --rm --network verso-e2e $E2E_ENV verso migrate
docker run -d --rm --name verso-e2e-app --network verso-e2e -p 18080:8080 $E2E_ENV verso

cd client && E2E_BASE_URL=http://localhost:18080 E2E_ADMIN_EMAIL=admin@e2e.test \
  E2E_ADMIN_PASSWORD=e2e-initial-pass-1 E2E_STUBBED_LOOKUP=1 npm run e2e

docker rm -f verso-e2e-app verso-e2e-db verso-e2e-books && docker network rm verso-e2e
```

Backend tests never call Open Library or Google Books either: every provider HttpClient in the test host
answers from the same recorded files (`tests/fixtures`, whose README says where each file came from).
