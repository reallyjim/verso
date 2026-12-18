# Verso

A self-hosted book library inventory. See [docs/SPEC.md](docs/SPEC.md) for the full specification and
[CLAUDE.md](CLAUDE.md) for the working rules.

**Status:** all v1 slices, (a) to (j), are complete: skeletons, configuration, health check, the SPA
served by the API, the Postgres schema with migrations, sign-in (cookie auth, anti-forgery, admin
bootstrap, invitations), books (the library page, book detail, and adding, editing and deleting books by
hand), adding a book by ISBN lookup (Open Library, with Google Books as an optional fallback), covers
(downloaded from the provider, or your own photo of a copy), search, filters and sort on the library page
with the view kept in the URL, bulk add with a handheld barcode scanner, export to JSON or CSV, and the
admin screens for users and invitations, plus running behind an HTTPS reverse proxy and backups.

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
| `GOOGLE_BOOKS_API_KEY` | No | Enables the fallback provider and its step in the cover chain |
| `LIBRARYTHING_DEV_KEY` | No | Enables the LibraryThing step in the cover chain (free developer key) |
| `OPENLIBRARY_BASE_URL` | No | Replaces `https://openlibrary.org/`; only for pointing end-to-end tests at a stub server |
| `OPENLIBRARY_COVERS_BASE_URL` | No | Replaces `https://covers.openlibrary.org/`; likewise only for end-to-end tests |
| `COVERS_PATH` | No (default `/data/covers`) | Cover storage directory |
| `TRASH_RETENTION_DAYS` | No (default `30`) | Days a deleted book stays in the Trash before it is removed for good |
| `ACTIVITY_RETENTION_DAYS` | No (default `365`) | Days activity log entries are kept before a daily job removes them |

## Trash and undo
Deleting a book only moves it to the **Trash**: it keeps its tags, notes, flags and photo, and disappears from
the library, search, the Summary and the export. The "Book deleted" message has an **Undo** button for 10
seconds. **Trash** in the sidebar (Members and Admins) lists deleted books with who deleted them, when, and the
days left; from there a book can be **restored** exactly as it was, **deleted forever** or the whole Trash
**emptied** (both ask first). A daily background job removes books that have been in the Trash longer than
`TRASH_RETENTION_DAYS`, together with their photo file. The edition and its shared cover are never removed.

## Tags
Tags are created when a book is given one, so spelling variants and tags no book has any more can pile up.
**Tags** in the Admin menu (Admins only) lists the library's tags with how many books have each, searchable and
sortable (kept in the URL). An admin can **rename** a tag (it changes on every book at once; a name another tag
has is refused), **merge** it into another (the books move over and the first tag is deleted), or **delete** it
(it is taken off every book; the books stay). Merge and delete ask first, cannot be undone, and also change
books in the Trash. Each change is in the activity log.

## Activity log
**Activity** in the Admin menu (Admins only) shows who changed what and when in the admin's library, newest first:
books added, edited, trashed, restored and deleted, bulk adds, edition edits, exports, and invitations, role
changes, disabled accounts, new, renamed and deleted libraries, moved users, and tag renames, merges and deletions. Filter by user (or **System**, for automatic actions
such as the Trash purge and the first-admin setup), action, kind and date range; the filters are kept in the URL.
An edit lists the changed fields, with the old and new value for short ones; the text of notes and descriptions,
passwords and invitation tokens are never stored. A book's detail page has a **History** link (Admins) that opens
the log for that book. Each entry is saved in the same database transaction as its change, no endpoint can edit or
delete one, and a daily job removes entries older than `ACTIVITY_RETENTION_DAYS`.

## Needs attention
**Needs attention** in the sidebar (Members and Admins) checks the library for gaps: books with no cover, no
publication year or no format, signed books with no notes, and possible duplicates (the same edition owned twice,
or records without an ISBN that share a title, first author and format; different ISBNs never match, so a hardcover
and a paperback are not flagged). Each check is a card with a count; open one to see its books ten at a time, each
with an **Edit** link (and **Refresh cover** for missing covers). A duplicate group lists its copies side by side
(ISBN, format, year, publisher, location, tags, date added, notes) with two ways to resolve it: **Both are real**
hides the group (a toast offers Undo for 10 seconds, and a new matching copy brings it back), or **Delete** on the
copy you do not want sends it to the Trash. There is no merge. Search, filters and sort narrow every card at once,
and the checks you show, the open cards and their pages are kept in the URL. Nothing else is changed
automatically, and fixing a book removes it from its list.

## Covers
A cover is looked up in the background, so adding a book never waits for it: the book appears at once with a
generated placeholder (its title and author on a theme color), and the cover swaps in a few seconds later.
The lookup is a chain of free sources, tried in this order until one has a picture of at least 100 pixels:

1. Open Library by cover ID, 2. Open Library by edition key (OLID), 3. Open Library by ISBN,
4. Google Books (only with `GOOGLE_BOOKS_API_KEY`), 5. another edition of the same work on Open Library
(labelled "Cover from another edition"), 6. LibraryThing (only with `LIBRARYTHING_DEV_KEY`; its status is
unverified, so check it works before relying on it). No paid source is used. The order is set in one place,
`BookProviderRegistration.AddCoverChain`; a paid source later is one more `ICoverProvider` there.

One worker looks at one book at a time, with at least 500 ms between external requests (Open Library asks
clients not to crawl its cover API), and every restart queues the books still waiting. A book no source has a
cover for is not tried again for 7 days. On a book's page, **Refresh cover** looks again (only a better
source replaces an existing cover), and the library page's menu has **Find missing covers** for every book
without one. If a source is down rather than lacking the cover, the book keeps waiting instead of being marked
as having none. Covers are downloaded once, only over `https` from the sources' own hosts (Open Library and
the archive.org servers it redirects to, Google Books, LibraryThing; at most 3 redirects, never a private
or local address), and checked by decoding them.

On a book's page you can add your own photo of your copy, for example the signed title page; it is shown
instead of the cover. A book marked as signed can also have a picture of its signature page, shown in the
book's Signature section (it does not replace the cover, and the book cannot be marked not signed until you
remove it). Every picture is decoded and saved again as a plain JPEG (at most 1200 pixels on its
longer side), which drops metadata such as a phone's GPS position; uploads must be JPEG, PNG or WebP, at
most 5 MB and at least 100 pixels on each side. Files live in `COVERS_PATH` (the `covers` volume in Docker
Compose) under opaque IDs, and are served at `/api/covers/{id}` to signed-in users. Image handling uses
[SkiaSharp](https://github.com/mono/SkiaSharp) (MIT). The app's footer credits Open Library (and Google
Books when configured), as Open Library asks.

Books added before the cover chain existed that have no cover are looked up on the first start after
updating.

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
- **Invitations:** Verso is invite-only. On **Admin → Invitations** an admin enters an email address and a
  role (Viewer, Member or Admin) and gets a one-time link, valid for 7 days, to send to the person themselves
  (there is no email delivery). The link is shown only once; **Copy link** needs HTTPS or localhost, and
  on plain http the button selects the link for Ctrl+C. Inviting the same email again revokes the earlier
  link, and an unused link can be revoked from the list. If a link was lost, has expired or was revoked,
  **Re-invite** on that row creates a fresh one for the same address, role and library (the old link stops
  working), and shows the new link once.
- **Users:** **Admin → Users** lists every account. **Disable** stops a user from signing in and ends their
  sessions on their next request; their books are kept. **Enable** undoes it. The **Role** drop-down on each
  row changes someone's role, and that also applies on their next request, without signing in again. An
  admin cannot disable their own account or the last admin who can still sign in, and the last admin cannot
  be demoted.
- **Roles:** a **Viewer** can browse, search, open details and see the Summary, but cannot change anything,
  look up an ISBN or export. A **Member** can also add, edit and delete books and covers, look up ISBNs,
  bulk add and export. An **Admin** can also use the admin pages. The screens hide what a role cannot do,
  and the API refuses it with 403 regardless.
- **Libraries:** each person belongs to one library, with its own books and tags. New people join the
  library of the admin who invited them. On **Admin > Users**, an admin can add a library, rename any library, delete a library that has no users or books, and choose a
  user's library from the table to move them; it applies on their next request, and the books they added
  stay in the library they were added to.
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

The container runs as a non-root user with `no-new-privileges`, restarts unless stopped, and logs one
line per request (method, path, status, duration; never query strings, headers or bodies).

### Behind a reverse proxy (HTTPS)
To use Verso beyond your own machine, put it behind a reverse proxy that terminates HTTPS (Caddy, nginx,
Traefik) and forwards to `app:8080`, and set `APP_BASE_URL` to the public `https://` address (invitation
links are built from it). The proxy must send `X-Forwarded-Proto` and `X-Forwarded-For`; Verso then
marks its cookies `Secure` and sends `Strict-Transport-Security`. Caddy and Traefik send these headers by
default; for nginx:

```nginx
location / {
    proxy_pass http://127.0.0.1:8080;
    proxy_set_header Host $host;
    proxy_set_header X-Forwarded-Proto $scheme;
    proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    client_max_body_size 6m;   # cover photos are at most 5 MB
}
```

Forwarded headers are trusted only from the same machine and private networks (127.0.0.0/8, 10.0.0.0/8,
172.16.0.0/12, 192.168.0.0/16, ::1, fc00::/7), which covers a proxy on the Docker network or the home LAN.
A proxy on a public address is not supported without changing `ReverseProxy.TrustedNetworks`.

### Deploying to Unraid (without a registry)
The image is built on your development machine and copied to the server over SSH with `docker save` and
`docker load`, so it is never published to Docker Hub or any other registry. Unraid runs it with Compose,
so `migrate` still runs before the app. The examples assume you log in as `root` to a server called
`tower`; use your server's name or IP.

**One-time setup on Unraid**

1. Enable SSH under *Settings → Management Access*.
2. Install the **Docker Compose Manager** plugin from Community Applications.
3. Create the covers folder. The app runs as user 1654, not Unraid's usual `nobody`, so the folder must
   belong to that user:
   ```bash
   ssh root@tower 'mkdir -p /mnt/user/appdata/verso/covers && chown -R 1654:1654 /mnt/user/appdata/verso/covers'
   ```

**Build and copy the image (each release)**, from the repository on your development machine:

```bash
TAG=$(git rev-parse --short HEAD)          # one tag per release makes rollback easy
docker build -t verso:$TAG .
docker save verso:$TAG | gzip | ssh root@tower 'gunzip | docker load'
```

Unraid is x86-64: when building on an ARM machine (such as an Apple Silicon Mac), add
`--platform linux/amd64` to `docker build`.

**The Compose stack.** In Compose Manager, add a stack named `verso` with this file. It differs from the
repository's `docker-compose.yml`: it uses the copied image instead of building one (`pull_policy: never`
stops Docker from looking for it online), and keeps covers in a folder under `appdata` instead of a
Docker volume.

```yaml
name: verso
services:
  migrate:
    image: verso:7fd7e11          # the tag you copied
    pull_policy: never
    env_file: .env
    command: ["migrate"]
    restart: "no"
  app:
    image: verso:7fd7e11
    pull_policy: never
    env_file: .env
    environment:
      COVERS_PATH: /data/covers
    ports:
      - "8080:8080"               # change the left side if 8080 is taken on the server
    volumes:
      - /mnt/user/appdata/verso/covers:/data/covers
    restart: unless-stopped
    security_opt:
      - no-new-privileges:true
    depends_on:
      migrate:
        condition: service_completed_successfully
    healthcheck:
      test: ["CMD", "curl", "-fsS", "http://localhost:8080/healthz"]
      interval: 10s
      timeout: 3s
      retries: 5
```

Put the `.env` file in the stack's folder (Compose Manager shows it; the default is below) and make it
readable only by root:

```bash
scp .env root@tower:/boot/config/plugins/compose.manager/projects/verso/.env
ssh root@tower chmod 600 /boot/config/plugins/compose.manager/projects/verso/.env
```

On the server's copy, set `APP_BASE_URL` to the address people will use (for example
`http://tower:8080`, or the `https://` address behind a reverse proxy); invitation links are built from
it. `ADMIN_EMAIL` and `ADMIN_INITIAL_PASSWORD` do nothing once the database has users. The server must be
able to reach `POSTGRES_HOST`. Then start the stack with **Compose Up** in the plugin, or over SSH from the
stack's folder with `docker compose -p verso up -d`.

**Updating.** Build and copy the new image, change both `image:` tags to the new one, and run Compose Up
again; `migrate` applies any new migrations before the app starts. To roll back, point the tags at the
previous image. That is only safe if the newer version added no migration; otherwise restore a database
backup taken before the update. Unraid's Docker tab cannot check for updates to an image that is not in a
registry, which is expected. Old images pile up: `docker image ls verso` lists them and
`docker image rm verso:<old-tag>` removes one.

**Notes.** A reverse proxy running on Unraid (Nginx Proxy Manager, SWAG, Traefik) has a private address,
so [Behind a reverse proxy](#behind-a-reverse-proxy-https) applies unchanged. For backups, the database
commands below are the same; back up the covers folder directly (or include it in Unraid's appdata
backup) instead of the `verso_covers` volume:

```bash
ssh root@tower 'tar czf - -C /mnt/user/appdata/verso/covers .' > verso-covers-$(date +%F).tar.gz
```

If copying images gets tedious, a private registry container on the server (`registry:2`) lets you
`docker push` and `docker pull` within your own network instead.

## Backup and restore
A backup is two things: the **database** (books, editions, users, invitations) and the **covers volume**
(the images). Take both at the same time so they match, keep copies off the machine, and try a restore now
and then. The commands use throwaway containers, so nothing needs installing; run them from the folder
where the backups should go. The database is the external server from `.env` (`192.168.1.76`, database
`verso`, user `verso_app`; each command asks for its password). Use a `postgres` image whose major version
is at least the server's (`SELECT version();`).

```bash
# Back up
docker run --rm -it -v "$PWD:/backup" postgres:17-alpine \
  pg_dump -h 192.168.1.76 -U verso_app -d verso -Fc -f /backup/verso-$(date +%F).dump
docker run --rm -v verso_covers:/data/covers:ro -v "$PWD:/backup" alpine \
  tar czf /backup/verso-covers-$(date +%F).tar.gz -C /data/covers .
```

```bash
# Restore (replaces what is there now; stop the app first)
docker compose stop app
docker run --rm -it -v "$PWD:/backup" postgres:17-alpine \
  pg_restore -h 192.168.1.76 -U verso_app -d verso --clean --if-exists --no-owner /backup/verso-2026-12-07.dump
docker run --rm -v verso_covers:/data/covers -v "$PWD:/backup" alpine sh -c \
  'rm -rf /data/covers/* && tar xzf /backup/verso-covers-2026-12-07.tar.gz -C /data/covers && chown -R 1654:1654 /data/covers'
docker compose start app
```

If `verso_app` is not a superuser, `pg_restore` may report errors about the `pg_trgm` extension (it cannot
drop or recreate it); the extension is still there, so those can be ignored. Any other error means the
restore is incomplete.

`verso_covers` is the Compose volume (project `verso`, volume `covers`); `docker volume ls` shows it. 1654
is the non-root user the app runs as. A backup made by an older version restores into a newer one: start
the app (or run `docker compose run --rm migrate`) after restoring, and pending migrations are applied.
The JSON export (above) is a readable extra copy of your books, but it is not a backup: it holds no users,
and Verso cannot import it.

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

The sign-in, admin, book, search, lookup, bulk-add, export and summary tests (`e2e/auth.spec.ts`, `e2e/admin.spec.ts`, `e2e/books.spec.ts`,
`e2e/search.spec.ts`, `e2e/lookup.spec.ts`, `e2e/bulk.spec.ts`, `e2e/export.spec.ts`, `e2e/summary.spec.ts`, `e2e/trash.spec.ts`, `e2e/attention.spec.ts`, `e2e/libraries.spec.ts`, `e2e/tags.spec.ts`, `e2e/activity.spec.ts`) change the admin's password and create accounts and books, so they are skipped unless you point them at a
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
