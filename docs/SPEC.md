# Verso: Book Library Inventory Specification (v3)

## 1. Overview

**Verso** is a web application for cataloguing a personal book library. A user adds books manually or by ISBN lookup, records details about the physical copy they own (condition, location, signed status), and searches and filters the collection.

The application is a **React single-page app (SPA)** talking to an **ASP.NET Core JSON API** backed by **PostgreSQL**. It is a **shared-library application**: one library that everyone with an account belongs to, accounts by invitation only, each person being an Admin, a Member or a Viewer of that library (section 7). It supports **more than one library** (for example for another household): an admin can create, rename and delete (empty) libraries and move a user from one to another (sections 5.1 and 7). Each user belongs to exactly one library at a time, and there is no library switcher.

The developer is the sole maintainer, is an experienced C#/.NET developer, and is new to React. The spec therefore favors few dependencies, strong conventions, generated code over hand-written glue, and includes learning notes (section 19).

## 2. Decisions and Assumptions

### Confirmed decisions

| Area | Decision |
|---|---|
| Backend | C# on the current .NET LTS (.NET 10; verify when starting), ASP.NET Core Web API |
| Database | PostgreSQL via EF Core (Npgsql) with EF Core migrations |
| Architecture | Domain-Driven Design, layered, multi-project solution |
| Frontend | React with strict TypeScript, built with Vite, as a SPA |
| UI | Tailwind CSS plus shadcn/ui; theme held in CSS variables (tweakcn for authoring) |
| Server state | TanStack Query. No Redux, Zustand or other global store |
| Routing | React Router |
| Forms | React Hook Form with Zod validation |
| API client | Generated from the backend's OpenAPI document; never hand-written |
| Users | Every account belongs to one library as an Admin, a Member or a Viewer. A new library starts at bootstrap; admins can add more and move users between them |
| Registration | Invite-only; an admin decides who is invited and with which role |
| Edition data | Shared catalog; an edition looked up once is reused |
| Signed flag | Boolean plus an optional free-text context note |
| Auth transport | HttpOnly cookie, same-origin, anti-forgery token sent as a header |
| Secrets | `.env` file; one application-wide key per provider; no rate limiting in v1 |
| Deployment | Docker Compose on a local machine; cloud later |

### Assumptions (recommended defaults; change any that are wrong)

| Area | Assumption |
|---|---|
| Edition vs. Copy | An `Edition` holds bibliographic data. A `Copy` is a physical book the user owns. Owning two copies of one ISBN is allowed. |
| Authors / genre | An edition has multiple ordered authors. A single "genre" field is replaced by free-form tags. Series is deferred. |
| Lookup providers | Open Library is primary (no key needed). Google Books is an optional fallback (key optional). |
| Optional extras | Reading status, personal rating and purchase price are kept as optional fields. |
| Cover images | Resolved through a free fallback chain (Open Library by cover ID, OLID and ISBN; Google Books; another edition of the same work; optional LibraryThing), downloaded and cached locally, with a generated placeholder and user-uploaded photos as the last resorts. No paid source in v1 (section 10). |
| Search | Case-insensitive text search with filters. No boolean or wildcard query syntax. |
| Hosting of SPA | The compiled SPA is served by the ASP.NET Core app (same origin), not a separate web server. |

## 3. Scope

### In v1
- Authentication, admin-managed invitations that add people to the library as Admin, Member or Viewer (section 7), and first-run admin bootstrap
- Add, edit and delete copies; create editions manually
- ISBN lookup with fallback provider and a shared edition cache
- Bulk add by handheld barcode scanner, typed ISBNs or a pasted list (section 8.5)
- Signed, first-edition and rare/collectible flags, plus custom tags
- Search, filter and sort, with state kept in the URL
- Cover lookup through a free fallback chain, local caching, a generated placeholder, and photo upload (section 10)
- Summary page: oldest and newest editions, most popular authors, books by era, format mix and signed books (section 12.6)
- Needs attention page: books with missing details or possible duplicates, for Members and Admins (section 12.7)
- Trash and undo: deleted copies are kept for 30 days and can be restored, for Members and Admins (section 12.8)
- Activity log: who changed what and when, visible to Admins only (section 12.9)
- JSON and CSV export
- Docker Compose deployment

### Deferred (design must not block these)
- One person belonging to several libraries at once, with a library switcher (the role would then be held per library; section 5.1)
- Per-person reading status, rating and notes (section 5.4)
- Per-library overrides of shared edition data
- External sign-in (Google, Microsoft, OIDC)
- Postgres row-level security
- Import (Goodreads, LibraryThing, CSV)
- Series, loan tracking, wishlist, camera-based barcode scanning (needs HTTPS; see 8.6), installable PWA, cloud object storage
- Rate limiting and per-user quotas
- Purchased UI blocks or templates (see section 12.5)
- Paid cover or metadata sources (for example ISBNdb or Bowker); the cover chain is built so one can be added later as another `ICoverProvider` (section 10.2)

## 4. Solution Structure

```
Verso/
├── src/
│   ├── Verso.Domain/                 # Entities, value objects, domain services, repository interfaces. No dependencies.
│   ├── Verso.Application/            # Use cases (commands/queries), DTOs, validation, provider interfaces
│   ├── Verso.Infrastructure/         # EF Core, Postgres, Open Library / Google Books clients, file storage
│   └── Verso.Api/                    # ASP.NET Core Web API, OpenAPI, auth, serves the built SPA from wwwroot
├── client/                           # React SPA (Vite + TypeScript); see section 12.2
├── tests/
│   ├── Verso.Domain.Tests/
│   ├── Verso.Application.Tests/
│   └── Verso.Integration.Tests/       # xUnit + Testcontainers (real Postgres), HTTP-level API tests
├── docs/
│   └── learning-react.md             # Maintained by Claude Code; see CLAUDE.md
├── docker-compose.yml
├── Dockerfile
├── .env.example
├── CLAUDE.md
└── SPEC.md
```

**Naming:** the project is called Verso. The repository root folder is `Verso/`, the solution file is `Verso.sln`, the root namespace and assembly prefix are `Verso`, and the Docker Compose project and image names are `verso`. Use "Verso" in the UI title, page titles and README.

Dependency rule (backend): Api → Application → Domain; Infrastructure → Application and Domain. Domain references nothing. The `client/` folder has no dependency on backend projects; it depends only on the generated OpenAPI client.

## 5. Domain Model

### 5.1 Aggregates

**Library** (aggregate root)
- `LibraryId`, `Name`, `OwnerUserId`, `CreatedAt`
- The first **Library** is created together with the first admin at bootstrap (`OwnerUserId` is that admin). An admin can create more (a unique name, case ignored) and rename any library, and delete one that is empty (below). Renaming follows the same rules ( changing only the capitalisation of its own name is allowed, and nothing else in the app holds the name, so members stay signed in and see the new name on their next page load). **Deleting.** A library is *empty* when it has no users (disabled accounts count, so move them out first) and no copies (the Trash counts, so delete forever or wait for the purge). Deleting anything else is refused with a 409 that says what is left. Deleting an empty library also removes its tags and its invitations. Its activity entries are **kept** (the log is append-only; there is no foreign key from `activity_log` to `libraries`) and are removed by the retention job like any other old entry, which writes no retention entry for a library that no longer exists. The deletion itself is recorded in the signed-in admin's library. Every account created later joins the **inviting admin's library** through an invitation; no one gets a personal library. All user-facing data hangs off a library.
- `LibraryMembership`: `LibraryId`, `UserId` (the key: a user has exactly one membership), `JoinedAt`. Moving a user to another library changes their membership; the copies and tags they added belong to the library, not to them, so they stay where they are. The current library for a request is found through the signed-in user's membership, so adding libraries later means allowing more memberships, not rewriting every query. In v1 the user's role (section 7) applies to this one library; when more libraries arrive the role should move onto the membership (section 20).

**Edition** (aggregate root, shared catalog, not library-scoped)
- `EditionId`
- `Isbn13` (unique, nullable for manual editions without an ISBN), `Isbn10` (nullable)
- `Title`, `Subtitle`, `EditionStatement` (e.g. "2nd printing")
- `Authors`: ordered list of author references (`Person`, with `Role` such as Author, Editor, Illustrator, Translator)
- `Publisher`, `PublicationYear`, `PageCount`, `Language`
- `Description` (work-level synopsis)
- `Format` (Hardcover, Paperback, MassMarketPaperback, Ebook, Audiobook)
- `CoverImageId` (nullable; see section 10)
- `CoverStatus` (Pending, Found, NotFound), `CoverSource` (nullable: OpenLibraryCoverId, OpenLibraryOlid, OpenLibraryIsbn, GoogleBooks, OtherEdition, LibraryThing), `CoverCheckedAt` (nullable timestamp of the last full run of the cover chain)
- `Version`, the concurrency token. Unlike on `Copy` it is an explicit counter raised only when the bibliographic data is edited, not Postgres `xmin`: the cover worker updates the cover fields seconds after an edition is created, and that must not make the user's already loaded edit form stale (a 409).
- `Source` (OpenLibrary, GoogleBooks, Manual), `SourceKey`, `FetchedAt`
- `Subjects`: raw provider subjects, kept for reference and tag suggestions

**Copy** (aggregate root, library-scoped; the thing the user owns)
- `CopyId`, `LibraryId`, `EditionId`
- `Condition` (New, LikeNew, VeryGood, Good, Fair, Poor)
- `Location` (free text: room, shelf)
- `IsSigned` (bool, default false) and `SignedNotes` (text, nullable). Notes are only meaningful when `IsSigned` is true. Example: "Inscribed 'To Jim, best wishes', signed at the 2019 Decatur Book Festival."
- `IsFirstEdition`, `IsRareCollectible` (bool)
- `Tags` (set of `Tag` values)
- `DateAcquired`, `PurchasePrice` (decimal, nullable, with currency code), `AcquisitionSource`
- `ReadingStatus` (Unread, Reading, Read, DidNotFinish), `PersonalRating` (1–5, nullable)
- `PersonalNotes` (text)
- `UserCoverImageId` (nullable; user photo overrides the edition cover when set)
- `SignatureImageId` (nullable; an optional picture of the signature page, only while `IsSigned` is true; section 10.6)
- `DeletedAt` (nullable), `DeletedByUserId` (nullable): set while the copy is in the Trash (section 12.8)
- `CreatedAt`, `UpdatedAt`, concurrency token (Postgres `xmin`)

**Invitation** (aggregate root)
- `InvitationId`, `LibraryId` (the inviter's library), `Email`, `TokenHash`, `Role` (Admin, Member or Viewer), `InvitedByUserId`, `ExpiresAt`, `AcceptedAt` (nullable), `RevokedAt` (nullable)

### 5.2 Supporting entities and value objects
- `Person` (shared): `PersonId`, `Name`, `SortName` ("Tolkien, J. R. R."), `ProviderKey` (nullable). Deduplicated by normalized name plus provider key when available.
- `Tag`: library-scoped, `Name` unique per library (case-insensitive). Created implicitly when first used.
- `DuplicateDismissal`: library-scoped record that a pair of copies was reviewed and both are real (section 12.7). `LibraryId`, `CopyAId` and `CopyBId` (the two copy IDs, stored with `CopyAId` smaller so a pair has exactly one row), `DismissedByUserId`, `DismissedAt`. It is per pair, not per copy. Composite foreign keys on `(LibraryId, CopyId)`, as the copy-to-tag join uses, delete a pair's rows when either copy is deleted forever or purged; a trashed copy keeps its rows so a restore keeps the decision.
- `ActivityEntry`: append-only record of a change, for the Admin activity log (section 12.9). `ActivityEntryId`, `LibraryId`, `OccurredAt`, `UserId` (nullable: null means **System**, for automatic actions with no signed-in user), `UserEmail` (copied at the time so the entry stays readable; null for System), `Action`, `EntityType` (Copy, Edition, Invitation, User, Library), `EntityId` (nullable), `Summary` (one readable line), `Details` (jsonb, nullable).
- `Isbn` value object: normalizes input (strips hyphens and spaces, uppercases an `X` check digit), validates the checksum, converts ISBN-10 to ISBN-13, and exposes both forms.
- `Money` value object: amount plus ISO currency code.

### 5.3 Invariants
- `Copy.SignedNotes` must be cleared when `IsSigned` is false.
- `Copy.SignatureImageId` can only be set while `IsSigned` is true. Marking a copy as not signed while it has a signature image is refused (400 on `isSigned`: remove the image first), so a checkbox never silently deletes a file.
- Title is required on every `Edition`; at least one author is required unless the edition is marked as having an unknown author.
- `PublicationYear` must be between 1000 and the current year + 2.
- `PersonalRating` is between 1 and 5.
- `Isbn13` is unique across Editions. A second Copy of the same Edition is allowed. The UI warns "You already own this edition" and lets the user continue.
- A Copy always belongs to exactly one Library; an Edition belongs to none.
- A trashed copy (`DeletedAt` set) is invisible to every query except the Trash, and counts as not owned: it does not trigger the "You already own this edition" warning.
- Every user has exactly one role (`Admin`, `Member` or `Viewer`) and, in v1, exactly one library membership. There is always at least one active `Admin`.

### 5.4 Shared editing and shared "personal" fields (v1 caveats)
Because the catalog is shared across libraries, editing a looked-up edition's title, publisher and similar fields edits the shared record directly. This is acceptable while the libraries belong to people who trust each other (one household, or friends). If libraries ever belong to strangers, edits must become per-library overrides, or edition edits must be restricted to admins. The `Source`/`FetchedAt` fields exist to make that migration straightforward. Do not add override logic now.

Everyone in the library works on the same copies. Admins and Members can edit editions and copies, and every change is visible to everyone in the library; Viewers cannot edit. `ReadingStatus`, `PersonalRating` and `PersonalNotes` live on the `Copy`, so with several members they hold **one value per copy, shared by all members**, not one per person. Per-person values would need a separate table keyed by user and copy; that is deferred (section 20). Do not add it now.

## 6. Persistence (PostgreSQL)

- EF Core with Npgsql; code-first migrations in the Infrastructure project, applied at startup in Development and by an explicit migrate command in Production.
- Primary keys are UUIDs generated by the application (UUIDv7 where available).
- Timestamps are `timestamptz` in UTC.
- Money is `numeric(12,2)` plus a 3-character currency code.
- Enums are stored as strings.
- Tables owned by a library carry `library_id` and are indexed on it: `copies`, `tags`, the copy-to-tag join and `duplicate_dismissals`.
- Required indexes: unique on `editions.isbn13` (partial, where not null); `copies(library_id, edition_id)`; `copies(library_id, reading_status)`; `copies(library_id)` where `deleted_at is null`; `activity_log(library_id, occurred_at desc)` and `activity_log(entity_id)`; unique `duplicate_dismissals(library_id, copy_a_id, copy_b_id)` with a check that `copy_a_id < copy_b_id`.
- Search: a generated `tsvector` column on `editions` (title, subtitle, author names, publisher) with a GIN index, plus `pg_trgm` GIN indexes on title and author name for fuzzy and prefix matching. The extension is enabled in a migration.
- Multi-library readiness: every query against library-owned data goes through a repository or query service that requires a `LibraryId`. EF Core global query filters on `Copy` and `Tag` apply the current library, resolved per request from the signed-in user's `LibraryMembership`. The `Copy` filter also excludes trashed copies; only the Trash queries ignore that part of the filter (section 12.8), and they still scope by library. Row-level security is deferred but must not be made impossible.

## 7. Authentication and Authorization

The SPA and API share one origin in production, and the Vite dev server proxies `/api` to the API in development. Authentication therefore uses a **cookie**, with no tokens in JavaScript-accessible storage.

- ASP.NET Core Identity (local accounts, email + password), cookie authentication, lockout on repeated failures, 12-character minimum password.
- Auth cookie: `HttpOnly`, `Secure` (when HTTPS), `SameSite=Lax` or stricter, sliding expiration with a sensible absolute limit.
- API endpoints return **401** (unauthenticated) and **403** (forbidden) as status codes. They never redirect to a login page. The SPA reacts to 401 by routing to `/login`.
- **Anti-forgery:** the API issues a readable anti-forgery token cookie and requires its value in a request header (e.g. `X-XSRF-TOKEN`) on every state-changing request (POST, PUT, PATCH, DELETE). The generated or shared API client attaches the header automatically in one place.
- **Roles.** Each user has one role. It applies to the one library they belong to, and it stays the same when an admin moves them to another library. Everyone in the library sees the same books.

  | Role | Can do |
  |---|---|
  | `Viewer` | Read only: browse, search, filter and sort, open copy and edition details, and see the Summary page. Cannot change anything (no adding, editing or deleting of copies, editions or tags, no ISBN lookup, no bulk add, no cover upload or refresh) and **cannot export**. No admin pages. |
  | `Member` | Everything a Viewer can do, plus add, edit and delete copies, editions and tags, look up ISBNs, bulk add, upload or refresh covers, export, see the Needs attention page, and view and restore deleted copies in the Trash. No admin pages. |
  | `Admin` | Everything a Member can do, plus the admin pages (users, invitations, tags and the activity log). |

  ISBN lookup counts as a change: it saves the edition to the shared catalog and calls outside services, so Viewers cannot use it.
- **Enforcement is in the API.** Two authorization policies: `CanEdit` (Member or Admin) and `CanAdmin` (Admin). Every endpoint that changes data, `POST /api/lookup/isbn` and `GET /api/export` require `CanEdit`; every `/api/admin` endpoint requires `CanAdmin`; other read endpoints (including the Summary) need only a signed-in user, except `GET /api/attention` and the Trash endpoints, which also require `CanEdit`. A Viewer's attempt to change anything, or to export, returns **403**. The SPA hides or disables edit controls for Viewers (section 12.4) as a courtesy, never as the protection.
- `GET /api/auth/me` returns the user's role so the SPA can adjust the UI.
- A role change or a disabled account takes effect on the user's **next request**: validate the Identity security stamp (or read the role from the database) on each request, and never rely on a role stored only in the cookie.
- **Registration is closed.** There is no public sign-up endpoint.
- **First-run bootstrap:** if no users exist at startup, create an Admin from `ADMIN_EMAIL` and `ADMIN_INITIAL_PASSWORD`. Require a password change at first login. Ignore these variables once any user exists.
- **Invitations:** an admin enters an email address and chooses a role (`Admin`, `Member` or `Viewer`). The system creates an `Invitation`, for the admin's library, with a single-use, expiring token (default 7 days; only the hash is stored). The admin page shows a copyable invite link (`{APP_BASE_URL}/accept-invite?token=...`). Sending email is out of scope for v1, but the design should allow an `IEmailSender` to be added. The invitee opens the link, sets a password, and gets an account in that library with the chosen role. No personal library is created.
- **Re-inviting.** An invitation that is still pending (its link was lost), expired or was revoked can be sent again from the invitations list (`POST /api/admin/invitations/{id}/reinvite`). It creates a **new** invitation for the same email address, role and library as the earlier one, with a new token and a new 7-day expiry, and revokes every earlier open invitation for that address, so only the newest link works. The answer carries the new link, shown once like any other. An accepted invitation cannot be sent again: the person already has an account (400). The activity log records it as an invitation created ("Re-invited {email} as {role}"), never with the link or token. For a pending invitation the SPA asks first, because its current link stops working.
- **Moving a user.** An admin chooses another library for a user (`PUT /api/admin/users/{id}/library`). It takes effect on the user's **next request** and they stay signed in: the per-request check that reads the role (above) also reads the membership, and replaces the library in the sign-in cookie when it differs. Moving a user into the library they are already in changes nothing. Admin pages are not scoped to a library: the user list shows every account with its library, and an admin can move any user (including, through the API, themselves; the page shows an admin's own library as text).
- Admin capabilities: list users with their library, change a user's role, move a user to another library, create, rename, delete and list libraries, list, revoke and re-send invitations, disable or enable a user. Admins cannot delete, disable or demote the last remaining admin.
- All API endpoints except login, accept-invite (and its token check) and `/healthz` require authentication. Admin endpoints require the `Admin` role.

## 8. ISBN Lookup

### 8.1 Flow
1. Normalize and validate the input with the `Isbn` value object. Reject invalid input with a clear validation error.
2. Look for an `Edition` with that ISBN-13 in the local catalog. If found, return it immediately with no external calls.
3. Otherwise call the primary provider (Open Library). If it returns nothing usable, call the fallback (Google Books) when a key is configured.
4. Merge provider results into an `Edition`, save it to the shared catalog with `CoverStatus = Pending`, queue cover resolution (section 10.3), and return the edition immediately. The cover never delays the lookup response.
5. The UI shows the result as a preview. The user confirms, optionally edits, and saves it as a new Copy. Fields filled from a provider are visibly marked.
6. Provider failures (timeout, 5xx) never block manual entry. The user sees "Couldn't reach the book database. You can enter details manually" and the form opens empty with the ISBN prefilled.

### 8.2 Open Library
- Edition: `GET https://openlibrary.org/isbn/{isbn}.json`, or `GET https://openlibrary.org/api/books?bibkeys=ISBN:{isbn}&format=json&jscmd=data` for a flattened record that includes resolved author names. Either is acceptable; use whichever gives the cleanest mapping, behind the `IBookMetadataProvider` interface.
- Description: follow the edition's work key (`/works/{id}.json`) to read `description`, which may be a string or an object with a `value` property. The edition record does not carry a real synopsis.
- Authors: resolve author keys (`/authors/{id}.json`) when the flattened endpoint is not used.
- Cover: handled by the cover chain (section 10.1). Prefer the `covers` array and the OLID from the edition record over the ISBN, because Open Library rate-limits cover access by identifiers other than cover ID and OLID. Always request with `?default=false` so a missing cover returns 404 and not a blank image.
- Send a descriptive `User-Agent` including a contact address, taken from `OPENLIBRARY_USER_AGENT`.
- Field mapping: title → Title; subtitle → Subtitle; authors → Authors; publishers[0] → Publisher; publish_date → PublicationYear (extract the four-digit year); number_of_pages → PageCount; works description → Description; subjects → Subjects (not auto-applied as tags).

### 8.3 Google Books (optional fallback)
- `GET https://www.googleapis.com/books/v1/volumes?q=isbn:{isbn}&key={GOOGLE_BOOKS_API_KEY}`
- Used only when Open Library returns no result or a result missing a title or author. If no key is configured, the fallback is skipped silently.
- Map `volumeInfo` fields to the same Edition shape. Providers must be interchangeable behind one interface.
- When `GOOGLE_BOOKS_API_KEY` is configured, the same client also serves the Google Books step of the cover chain (section 10.1).

### 8.4 Resilience
- 5-second timeout per provider call, one retry with backoff on transient errors, and a circuit breaker so an outage doesn't slow every request (`Microsoft.Extensions.Http.Resilience` or Polly).
- Handle missing and partial data. A partial result is still useful.
- Cache negative results (ISBN not found) for 24 hours to avoid hammering providers.
- No per-user rate limiting in v1. A single shared key per provider.
- The same timeout, retry and circuit-breaker policy applies to cover providers and cover downloads. Each provider uses its own named HTTP client, so one provider's outage does not open another's breaker.

### 8.5 Bulk add and handheld scanner entry

One page (`/books/bulk`) builds a **session queue** of ISBNs from three input methods that all behave identically after parsing: (1) a handheld barcode scanner, (2) typing an ISBN and pressing Enter, (3) pasting a list (one per line or comma-separated, maximum 100). Lookups reuse the single-ISBN endpoint; there is **no bulk lookup endpoint**. Saving uses one batch endpoint (8.5.6).

#### 8.5.1 Scanner hardware and settings
- Supported device class: any USB (receiver dongle) or Bluetooth handheld scanner that works as a **HID keyboard**, i.e. it "types" the digits and sends Enter. No drivers, no HTTPS and no camera permission are needed, and it works on `http://localhost` or the home network.
- Required scanner settings: HID keyboard mode (not serial/SPP), EAN-13 enabled, **Enter (CR) sent after each scan**. Optional: disable the 5-digit price add-on (EAN-5) if the scanner supports it; the app tolerates it either way (8.5.2).
- An imager-type (CMOS/CCD) scanner is preferred over a basic laser for glossy dust jackets and curved spines.
- The README includes a "Scanner setup" section: how to put the scanner in HID mode, how to enable the Enter suffix, and a quick test (scan a book into any text editor; expect 13 digits plus a newline, or 18 digits if the add-on is read).

#### 8.5.2 Input handling
- The page has one text input that is focused on load and refocused after every action (adding a row, changing quantity, dismissing a dialog), except while the user is editing another field or a dialog is open. The app does **not** attach global key listeners.
- Pressing Enter submits the input value to a single pure function, `normalizeScan(raw)`, which is the only place ISBN input parsing lives (shared by scanned, typed and pasted input):
  - trims whitespace and removes hyphens and spaces
  - 13 digits beginning 978 or 979 → ISBN-13
  - 18 digits (EAN-13 plus 5-digit add-on) → the first 13 digits
  - 10 characters (digits, final `X` allowed) → ISBN-10, converted to ISBN-13
  - anything else → invalid, with a reason such as "Not a book barcode" or "Check digit doesn't match"
- Checksums are verified client-side for instant feedback. The server revalidates everything.

#### 8.5.3 Queue behavior
- Each accepted entry adds a row immediately and starts a lookup via `POST /api/lookup/isbn` with limited concurrency (3 at a time). Row states: Looking up, Found, Already owned, Not found, Invalid, Error.
- Scanning the same ISBN again within 1 second is treated as a double trigger and ignored. Scanning it again later increments that row's **quantity**, so two copies of one book are easy to enter.
- Row actions: remove; change quantity (1–20); for *Already owned*, a toggle "Add another copy" (off by default, so duplicates are never created by accident); for *Not found* and *Error*, "Enter manually", which opens the add form with the ISBN prefilled and returns the finished book to the queue.

#### 8.5.4 Session defaults
A panel sets defaults applied to every copy created from the session: location, condition, tags, reading status, acquisition source and date acquired. All are optional. Defaults persist for the life of the session (see 8.5.7).

#### 8.5.5 Feedback while scanning
The user's eyes are on the book, not the screen, so feedback is audible and large:
- A prominent "last scan" panel shows the cover thumbnail (or the placeholder until the cover arrives), title and status of the most recent entry. A row is "Found" as soon as the metadata arrives; it never waits for the cover.
- Distinct short tones for success, already owned, and not found or invalid, generated with the Web Audio API (no audio files). A mute toggle is remembered in the browser.
- Counters show scanned, found, and needing attention.

#### 8.5.6 Saving the session
- "Save N books" sends `POST /api/copies/batch` (maximum 100 items). Each item carries `editionId`, `quantity` and the session defaults. The response reports per-item success or failure; failed rows stay in the queue with the error shown.
- Only Found rows (and Already owned rows with the toggle on) are saved. Not-found, invalid and unresolved rows stay in the queue until fixed or removed.
- Each unit of quantity creates a separate Copy of the same Edition.

#### 8.5.7 Session persistence
The queue's ISBNs, quantities and session defaults are kept in the browser's local storage so a refresh or accidental navigation doesn't lose a long scanning session. On reload, rows are re-looked-up (fast, because the catalog caches editions). The saved session is cleared after a successful save or by "Clear session".

#### 8.5.8 Paste list
A textarea accepts a pasted list. Each line goes through `normalizeScan` and joins the same queue.

### 8.6 Camera scanning (deferred)
Live camera scanning in the browser requires a secure context (HTTPS, or `localhost`), so it is out of v1 for local deployment. When added later, it must feed the same `normalizeScan` function and session queue, use the browser's `BarcodeDetector` with a ZXing/WebAssembly fallback, confirm a code across several consecutive frames before accepting it, and release the camera stream when leaving the page. A photo-capture fallback (a file input with `capture`) works without HTTPS.

## 9. Search, Filter, Sort

**Search box:** one field searching title, subtitle, author, ISBN (exact or prefix), publisher, tags and personal notes. The API uses the full-text index first, with trigram matching for typos and partial words. The client debounces input (about 300 ms) before it changes the query.

**Filters:** author, tag, format, condition, reading status, signed, first edition, rare/collectible, location, publication-year range, date-acquired range.

**Sort:** title, author (sort name), tag (the copy's alphabetically first tag; there is no genre field), publication year, date added, date acquired, page count; ascending or descending. In the list view the Title, Author and Year column headers sort too: a click sorts by that column in its natural direction, a second click reverses it, and an arrow shows the direction (`aria-sort` for screen readers).

**Presentation:** paginated grid of cover cards (default 24 per page) with a list-view toggle. Flag badges (Signed, First Edition, Rare) appear on cards.

**URL as the source of truth:** search text, filters, sort, page and view mode live in the URL query string. Reloading, sharing or bookmarking a URL reproduces the same view, and the browser back button steps through previous views. The TanStack Query key is derived from these URL values.

## 10. Cover Images

Not every book has a cover in every source, so cover lookup is a **fallback chain of free sources**, followed by local last resorts. No paid source is used in v1.

### 10.1 The chain

The resolver tries each step in order and stops at the first image that passes validation (10.5). A step is skipped when its prerequisite is missing (no key, no identifier).

| # | Source | How | Notes |
|---|---|---|---|
| 1 | Open Library, by cover ID | `https://covers.openlibrary.org/b/id/{coverId}-L.jpg?default=false`, using the first positive ID in the edition record's `covers` array | Ignore zero or negative IDs. Access by cover ID is not rate-limited like ISBN access. |
| 2 | Open Library, by OLID | `https://covers.openlibrary.org/b/olid/{olid}-L.jpg?default=false`, using the edition's OLID (`SourceKey`) | Same note as step 1. |
| 3 | Open Library, by ISBN | `/b/isbn/{isbn13}-L.jpg?default=false`, then the ISBN-10 form if the edition has one | At most two requests. Open Library rate-limits access by identifiers other than cover ID and OLID, so this comes after steps 1 and 2. |
| 4 | Google Books | The volume found with `q=isbn:{isbn13}`; take the largest size present in `volumeInfo.imageLinks` (extraLarge, large, medium, small, thumbnail, smallThumbnail), upgraded to `https` | Only when `GOOGLE_BOOKS_API_KEY` is set. Often a small image. Remove any page-curl parameter (`edge=curl`) from the URL; verify this when implementing. |
| 5 | Another edition of the same work | Open Library `/works/{workId}/editions.json` (one request, up to 50 editions); take the first edition with a positive cover ID, preferring the same language and format | Sets `CoverSource = OtherEdition`. The UI labels it "Cover from another edition". |
| 6 | LibraryThing | `https://covers.librarything.com/devkey/{key}/large/isbn/{isbn}` | Optional; only when `LIBRARYTHING_DEV_KEY` is set. Free, but its current status is unverified: treat the 1×1 transparent image it returns for a missing cover as a miss, respect its daily limit, and confirm it still works before relying on it. |

If every step misses, the edition has no stored cover and the SPA shows a **generated placeholder** (10.6). A **user photo** on a Copy (10.6) always overrides everything above for that copy.

### 10.2 Provider abstraction

- `ICoverProvider` (defined in Application, implemented in Infrastructure): `Name`, `Source` (the `CoverSource` the step supplies, which also tells the resolver which steps rank before a given source) and `FindAsync(CoverQuery, CancellationToken)`, returning a `CoverCandidate?`. A step throws `BookProviderUnavailableException` when its source cannot be reached, so "no cover there" is never confused with "could not ask". `CoverQuery` carries `Isbn13`, `Isbn10`, the Open Library OLID, cover IDs and work key, language, and format. `CoverCandidate` carries the downloaded image bytes (already size-capped), the content type and the `CoverSource`.
- A `CoverResolver` application service runs the providers in order. The order is defined in one place in code (the dependency-injection registration), not in environment variables.
- Adding a paid source later means implementing `ICoverProvider` and adding it to that list. Nothing else changes.
- The Open Library identifiers (cover IDs, work key) come from the provider record. A refresh (10.4) re-reads that record through the edition's `SourceKey`, so nothing extra is persisted beyond the fields in section 5.1.

### 10.3 When it runs

- **Asynchronously.** When an edition is saved with an ISBN (lookup, or a manual edition), it is saved with `CoverStatus = Pending` and queued on an in-process queue (`System.Threading.Channels` with a `BackgroundService`). The lookup response does not wait for it. A manual edition with no ISBN and no provider record skips the chain and is saved as `NotFound`.
- **Gently.** One worker handles one edition at a time, with at least 500 ms between external requests. Scanning a whole shelf must not hammer Open Library, which asks clients not to crawl its cover API.
- **Outcome.** On success the image is stored through `ICoverStorage`, and `CoverImageId`, `CoverSource`, `CoverStatus = Found` and `CoverCheckedAt` are set. If every step misses, `CoverStatus = NotFound` and `CoverCheckedAt` is set. If no step found a cover but one could not be reached (an outage, a rate limit, an open circuit breaker), the edition stays `Pending` instead: an outage is not "no cover", and a restart or "Find missing covers" tries again. On startup the service re-queues any edition still `Pending`, so a restart never strands one.
- **Client.** Edition responses include `coverStatus`. While it is `Pending`, the edition query refetches every 2 seconds for up to 30 seconds (`refetchInterval` in TanStack Query). The lookup preview, bulk-add rows and the library grid show the placeholder until the cover arrives, then swap it in.

### 10.4 Retrying

- An edition marked `NotFound` is not retried automatically for 7 days.
- **Refresh cover** (copy detail and edit page) is offered when the edition has no cover or only an `OtherEdition` cover. It sets the edition back to `Pending` and queues it (`POST /api/editions/{id}/cover/refresh`). An existing cover is replaced only by one from a different, better step; if nothing better is found, the current cover stays.
- **Find missing covers** (library page menu) queues every edition in the current library that is `NotFound` for more than 7 days or still `Pending` (`POST /api/covers/find-missing`, which returns the number queued). It never touches an edition that already has a cover.

### 10.5 Validation, storage and safety

- Accept image content types only (JPEG, PNG, WebP), a size limit of 5 MB enforced while streaming, and content that actually decodes as an image. Reject any image smaller than 100 px on either side; this also rejects the 1×1 placeholder images some services return. Strip metadata and re-encode.
- Cover URLs come from third-party data and must not be trusted. Fetch only over `https` from an allowlist of hosts: Open Library (including its redirects to archive.org storage hosts), Google Books and Google image hosts, and LibraryThing. Check every redirect hop against the allowlist, follow at most 3 redirects, and never connect to private, loopback or link-local addresses.
- Download once and serve from your own storage. Do not hotlink. Files are stored through `ICoverStorage` under an opaque ID in `COVERS_PATH` and served at `/api/covers/{id}` with long-lived cache headers.
- Attribution: Open Library asks for a courtesy link back. The footer says "Book data and covers from Open Library" with a link, and adds Google Books when that provider is configured (the SPA reads that from `GET /api/about`).

### 10.6 User photos and the placeholder

- A user can upload their own photo for a Copy. It is validated and stored the same way and linked through `UserCoverImageId`. It takes priority over the edition cover for that copy.
- **Signature image.** A copy marked as signed can also have an optional picture of its signature page (`SignatureImageId`). It is uploaded, validated (by content, type and size, at most 5 MB), re-encoded and stored exactly like a user photo, and served from `/api/covers/{id}`. It is separate from the cover: it never replaces the cover and does not appear on library cards, the Summary or Needs attention. Uploading again replaces it and deletes the old file; removing it deletes the file. A copy that is not signed cannot have one (400 on `isSigned`). The image goes with the copy: it stays while the copy is in the Trash and is deleted when the copy is deleted forever or purged (section 12.8). It is included in the export as `signatureImageId` (JSON) and "Signature image ID" (CSV).
- On the copy detail page, a signed copy has a "Signature" section with the signed notes and the picture, if any (alt text "Signature page of {title}"); selecting the picture opens it full size, like the cover. Members and Admins see Add, Replace and Remove controls there; Viewers only see the picture. A signed copy without notes or a picture shows the section to editors only.
- The placeholder is a `CoverPlaceholder` component in `components/shared`. It draws the title and author on a colour derived from a hash of the title (theme-aware, correct book aspect ratio). Nothing is stored for it.
- The copy detail page shows a caption "Cover: {source}" and a "Cover from another edition" badge when the source is `OtherEdition`. Library cards show only a small icon for that case.
- On the copy detail page, selecting a real cover opens it in a popup sized to fit the window (up to full height, not scaled up); selecting the large cover, pressing Escape or clicking outside closes it. The generated placeholder is not clickable.

### 10.7 Storage interface

`ICoverStorage` is an interface so a cloud object-storage implementation can replace the volume later.

## 11. API Design

### 11.1 Conventions
- JSON over HTTP, base path `/api`. The API publishes an OpenAPI document (served in Development and also written to a file during the build for client generation).
- Resource-oriented routes, plural nouns, standard verbs and status codes (200, 201 with `Location`, 204, 400, 401, 403, 404, 409, 422 only if needed).
- Errors use **RFC 7807 problem details**. Validation errors use the standard `errors` dictionary keyed by field name so the client can attach messages to form fields.
- Lists are paginated: query `page` and `pageSize`; response `{ items, total, page, pageSize }`.
- Updates use optimistic concurrency. A stale write returns 409 and the client offers to reload.
- Enums are serialized as strings. DTOs are explicit; EF entities are never returned.

### 11.2 Endpoints

| Area | Endpoints |
|---|---|
| Auth | `POST /api/auth/login`, `POST /api/auth/logout`, `GET /api/auth/me`, `POST /api/auth/change-password`, `GET /api/auth/invitations/{token}` (validity check), `POST /api/auth/accept-invite` |
| Copies | `GET /api/copies` (search, filters, sort, paging), `GET /api/copies/{id}`, `POST /api/copies`, `POST /api/copies/batch` (up to 100 items, per-item results), `PUT /api/copies/{id}`, `DELETE /api/copies/{id}` |
| Editions | `GET /api/editions/{id}`, `POST /api/editions` (manual), `PUT /api/editions/{id}` |
| Lookup | `POST /api/lookup/isbn` (body: `{ isbn }`; returns an edition preview and whether the library already owns it) |
| About | `GET /api/about` (which optional data sources are configured, for the footer's attribution) |
| Facets | `GET /api/facets` (authors, tags, locations, formats for filter controls) |
| Summary | `GET /api/summary` (all Summary page sections for the current library in one response; section 12.6) |
| Attention | `GET /api/attention` (count per check), `GET /api/attention/{check}` (paged items; `check` is a key from section 12.7); both take the library list's filters, and the second takes a sort (section 12.7); `POST /api/attention/duplicate-dismissals` (body `{ copyIds }`, marks a duplicate group as reviewed) and `DELETE /api/attention/duplicate-dismissals?copyIds=…` (undo); both require `CanEdit` |
| Trash | `GET /api/trash` (paged), `POST /api/trash/{copyId}/restore`, `DELETE /api/trash/{copyId}` (delete forever), `POST /api/trash/empty` |
| Tags | `GET /api/tags` |
| Covers | `GET /api/covers/{id}`, `POST /api/copies/{id}/cover`, `DELETE /api/copies/{id}/cover`, `POST /api/copies/{id}/signature-image` (multipart `file`; 400 for a book that is not signed or a file that is not a picture), `DELETE /api/copies/{id}/signature-image`, `POST /api/editions/{id}/cover/refresh`, `POST /api/covers/find-missing` |
| Export | `GET /api/export?fileFormat=Json|Csv` (default `Json`) plus the same filter and sort parameters as the list |
| Admin | `GET /api/admin/users` (each user has `libraryId` and `libraryName`), `GET /api/admin/libraries` (name, member count and book count, the Trash included), `POST /api/admin/libraries` (body: `{ name }`; 400 for a blank or taken name), `PUT /api/admin/libraries/{id}` (body: `{ name }`; renames; 400 for a blank, over-long or taken name, 404 for an unknown library; returns the library with its counts), `DELETE /api/admin/libraries/{id}` (204; 409 if the library still has users or books; 404 for an unknown library), `PUT /api/admin/users/{id}/library` (body: `{ libraryId }`; 404 for an unknown user or library), `POST /api/admin/users/{id}/disable`, `POST /api/admin/users/{id}/enable`, `PUT /api/admin/users/{id}/role` (body: `{ role }`), `GET /api/admin/tags` (every tag of the current library with its book count), `PUT /api/admin/tags/{id}` (body: `{ name }`; 400 for a blank, over-long or taken name, 404 for an unknown tag), `POST /api/admin/tags/{id}/merge` (body: `{ targetId }`; 400 for the same tag or an unknown target, 404 for an unknown tag), `DELETE /api/admin/tags/{id}` (204; 404 for an unknown tag), `GET /api/admin/activity` (paged; filters in section 12.9), `GET /api/admin/invitations`, `POST /api/admin/invitations`, `POST /api/admin/invitations/{id}/reinvite` (a new invitation with the same email, role and library; 201 with the one-time link; 400 if the person now has an account; 404 for an unknown invitation), `DELETE /api/admin/invitations/{id}` |
| Ops | `GET /healthz` |

**Permissions.**
- `GET` endpoints need any signed-in role (including the Summary and `/api/auth/me`), except `GET /api/export`, `GET /api/attention` and every `/api/trash` endpoint, which need Member or Admin.
- `POST`, `PUT` and `DELETE` on copies, editions and covers, and `POST /api/lookup/isbn`, also need Member or Admin.
- Viewers get 403 on everything that needs Member or Admin.
- `DELETE /api/copies/{id}` moves the copy to the Trash; it does not remove it (section 12.8).
- Everything under `/api/admin`, including the activity log, needs Admin (Members and Viewers get 403).

See section 7.

## 12. Frontend

### 12.1 Stack

- React (current stable), strict TypeScript, Vite
- Tailwind CSS (v4) and shadcn/ui components
- React Router for routing
- TanStack Query for all server data
- React Hook Form with Zod for forms and validation
- A typed API client generated from the OpenAPI document (orval or openapi-typescript with a thin fetch wrapper; pick one and document it)
- Lucide icons
- Tests: Vitest and React Testing Library for components and hooks, MSW to mock the API in tests, Playwright for end-to-end flows
- Tooling: ESLint (with `eslint-plugin-react-hooks` rules as errors) and Prettier. The React Compiler is enabled so manual memoization is not needed.

### 12.2 Structure

```
client/
├── src/
│   ├── app/                 # App shell, providers (QueryClient, Router), error boundary
│   ├── routes/              # Route components, one per page
│   ├── features/            # Feature folders: library, books, lookup, bulk-add, summary, attention, trash, admin (users, invitations, activity), auth, export
│   │   └── <feature>/       #   components/, hooks/ (query + mutation hooks), schemas.ts
│   ├── components/
│   │   ├── ui/              # shadcn/ui components (added with the shadcn CLI; owned by the repo)
│   │   └── shared/          # App-specific reusable components (BookCard, CoverPlaceholder, FlagBadge, ConfirmDialog)
│   ├── api/
│   │   ├── generated/       # Generated client. Never edited by hand
│   │   └── client.ts        # Fetch wrapper: base URL, anti-forgery header, 401 handling
│   ├── lib/                 # Utilities
│   └── styles/              # Tailwind entry, theme CSS variables
├── e2e/                     # Playwright tests
├── index.html
├── vite.config.ts           # Dev proxy for /api to the API
└── package.json
```

### 12.3 State and data rules

- **Server data lives in TanStack Query**, not in component state, Context or a store. There are no `useEffect` calls that fetch data.
- Query keys follow one convention: `['copies', 'list', filters]`, `['copies', 'detail', id]`, `['facets']`, `['summary']`, `['attention', filters]`, `['trash']`, `['activity', filters]`, `['auth', 'me']`, and so on. Mutations invalidate the affected keys instead of updating the UI by hand.
- **View state lives in the URL** (section 9). Ephemeral UI state (dialog open, hover) lives in `useState`.
- Forms use React Hook Form with a Zod schema. Server validation errors (problem details) are mapped back onto the matching fields.
- Auth state is the `['auth', 'me']` query. A global handler for 401 responses clears it and routes to `/login`.
- Loading, empty and error states are handled explicitly on every data-driven screen (skeletons for loading, helpful empty states, retry on error).

### 12.4 Routes and screens

| Route | Purpose |
|---|---|
| `/login` | Sign in |
| `/accept-invite?token=` | Validate invite token, set password, create account |
| `/change-password` | Required after bootstrap login; also available from the user menu |
| `/` | Library: search, filters, sort, card grid or list, pagination, count of books |
| `/books/new` | Add book: ISBN field with Lookup; edition preview; manual form fallback |
| `/books/bulk` | Bulk add: handheld scanner, typed or pasted ISBNs build a session queue with session defaults; review and save |
| `/books/:copyId` | Copy detail: all edition and copy fields, cover, flags |
| `/books/:copyId/edit` | Edit: signed checkbox reveals the context note; tag editor; cover upload, cover note with "Refresh cover" |
| `/summary` | Summary: oldest and newest editions, most popular authors, books by era, format mix, signed books (section 12.6) |
| `/attention` | Needs attention: books with missing details or possible duplicates (section 12.7); Members and Admins |
| `/trash` | Trash: restore or permanently delete deleted copies (section 12.8); Members and Admins |
| `/export` | Choose JSON or CSV; optionally export the current filter results |
| `/admin/users` | List users, change a user's role, disable and enable users |
| `/admin/invitations` | Create (choosing Admin, Member or Viewer), copy, revoke and re-send invitations |
| `/admin/tags` | Tags: rename, merge and delete the library's tags; Admins only (section 12.10) |
| `/admin/activity` | Activity log: who changed what and when; Admins only (section 12.9) |
| `*` | Not found |

Unauthenticated users are redirected to `/login` and returned to their original page after sign-in. Admin routes are hidden from non-admins and also enforced by the API. For Viewers the SPA also hides every control that changes data (Add book, Bulk add, Edit, Delete, cover upload, Refresh cover, Find missing covers) and the Export, Needs attention and Trash links, and redirects `/books/new`, `/books/bulk`, `/books/:copyId/edit`, `/export`, `/attention` and `/trash` to the library with a toast; the API enforces the same rules with 403. The API serves `index.html` for unknown non-API paths so deep links and reloads work.

Destructive actions (delete copy, revoke invitation, disable user) require a confirmation dialog. Success and error feedback appears as toasts. Forms show field-level validation messages.

### 12.5 UI foundation and theming

- Components come from **shadcn/ui**, added individually with the shadcn CLI. They are copied into `client/src/components/ui/` and owned by the repo.
- The visual theme (colors, radius, fonts, dark mode) is expressed **only as CSS variables** in `client/src/styles`, in the format shadcn/ui expects. Theme values are authored with the tweakcn visual editor and pasted in. No hard-coded colors in components.
- The app shell (sidebar or top navigation, user menu, page layout) starts from a free Vite-based shadcn dashboard template or from shadcn/ui's own sidebar and dashboard blocks. Only the shell, layout and auth-page styling are kept. Demo apps, charts and unused pages are deleted.
- Icons: Lucide. Fonts: open-source fonts only.
- **Logo and brand assets** live in `client/public/` and are fixed-colour files, the one exception to "no hard-coded colors": `logo.svg` (full mark, used on the sign-in pages), `favicon.svg` and `favicon.ico` (simplified mark for small sizes, also used in the sidebar), `apple-touch-icon.png`, and `logo-wordmark.svg` (horizontal logo with the name outlined, for the README and sharing). The mark is an open book in earth tones: a leather-brown cover, a parchment verso (left) page carrying a V, a cream recto page, and an oxblood ribbon running down the gutter. Do not recolour or redraw it; to change it, replace the files.
- **Theme (parchment, leather, oxblood):** the logo's palette, as plain hex CSS variables in `client/src/styles/index.css`. Light: background `#FAF5E9`, foreground `#2B1D14`, primary (leather) `#5A3825`, secondary `#EBDDB9`, muted `#F1E7D0`, accent `#E0CFA3`, destructive `#B3261E`, form-field border (`--input`) `#9A8259`, focus ring (oxblood) `#8E2B26`. Dark: background `#1B1410`, foreground `#F0E6D0`, primary `#D8BC8E`, destructive `#E5645B`, ring `#C4553F`. The sidebar stays parchment in light mode so the logo's brown cover shows against it. The five chart colors (`--chart-1` to `--chart-5`: leather, oxblood, ochre, sage, teal) have lighter dark-mode variants, and they also tint the cover placeholder. The flag badges use their own theme variables (`--flag-signed`, `--flag-first`, `--flag-rare`, each with a `-foreground`): Signed is oxblood (the ribbon), First edition is ochre, Rare is teal. Each badge keeps its text label, so colour is never the only signal. Headings use Crimson Text (open license, self-hosted in `client/public/fonts/`); body text stays Geist. Keep text and control contrast at WCAG AA (4.5:1 for text, 3:1 for form-field borders and focus rings), and re-check it after any colour change.
- **Restyling from a purchased or downloaded HTML template (later):** rebuild screens one at a time with shadcn components in the template's style. Extract its colors, fonts, radii and spacing into the theme variables first, then rebuild the layout. Do not copy markup 1:1, do not carry over jQuery or template JavaScript, and replace the template's fonts, icons and demo images unless their license allows reuse. Compare against screenshots of the template after each screen.
- **Purchased blocks (later):** acceptable if they are plain React components installable through the shadcn CLI and work in a Vite SPA (not tied to Next.js features such as server components or `next/image`). Templates built for Next.js or Astro are treated as design reference, not drop-in code.
- Responsive from phone width up (single column on mobile, multi-column grid on desktop). Target WCAG 2.1 AA for the core flows. Use shadcn/Radix primitives for dialogs, menus and form controls so keyboard and screen-reader behavior comes built in.

### 12.6 Summary page

A read-only page at `/summary`, linked from the main navigation, that shows the shape of the current library at a glance. It is a view over data the app already has; it adds no fields to the domain model.

**Definitions**
- Every number is scoped to the current library.
- A count is a count of **copies** unless a section says otherwise. "Editions" means distinct editions, so two copies of one edition appear once in the oldest and newest lists.
- **Year always means the edition's `PublicationYear`**, the year of the printing the user owns, not the original publication year of the work. A 2015 reprint of a 1937 novel counts as 2015. The page says so under the era chart and the oldest/newest lists (open item in section 20).
- An edition with no publication year is left out of the year-based sections. Each of those sections says "Based on N of M" when anything was left out, so a gap is not mistaken for a trend.

**Page header:** the title "Summary" and the total number of copies. A library with no copies shows one empty state with a link to `/books/new`, and none of the sections below.

**Sections (one card each)**

1. **Oldest and newest editions.** Two lists of 5 editions each, ordered by `PublicationYear` ascending and descending. Ties are broken by title. Each row shows the cover (or placeholder), title, first author and year, and links to the detail page of that edition's earliest-added copy. If the library has 10 or fewer editions with a year, the two lists overlap; show both anyway.
2. **Most popular authors.** The top 10 people with Role = Author (editors, illustrators and translators are not counted), ranked by number of copies. Each row shows the name, the copy count as a bar, and the number of distinct editions as a secondary figure. Ties are ordered by `SortName`. A row links to the library list filtered to that author.
3. **Books by era.** A column chart of copies per decade of `PublicationYear`. Decades from 1900 onward are shown individually. Everything before 1900 is collapsed into one "Before 1900" bar. The chart covers every decade from the first to the last one that has a book, including empty decades as zero, so gaps are visible. A bar links to the library list filtered to that publication-year range ("Before 1900" filters to year 1899 and earlier).
4. **Format mix.** Copies per `Format` (Hardcover, Paperback, MassMarketPaperback, Ebook, Audiobook) as a donut or bar chart, with each count and percentage listed beside it. Formats with no copies are omitted. A segment links to the library list filtered to that format.
5. **Signed books.** The number and percentage of copies with `IsSigned`, then up to 6 signed copies, most recently added first, each with cover, title, author and the first line of `SignedNotes` when present. A "View all signed" link opens the library list filtered to signed.

**API**
- `GET /api/summary` returns every section above in one response, so the page makes one request and the sections appear together. The response contains: `totalCopies`; `editionsWithYear` and `editionsTotal`; `oldest` and `newest` (lists of edition summaries with cover ID, title, first author, year and the copy ID to link to); `authors` (person ID, name, copy count, edition count); `eras` (decade start, copy count, with the "before 1900" bucket flagged); `formats` (format, copy count); and `signed` (count, plus the recent copies).
- Era buckets: the "before 1900" bucket is sent with `isBefore1900: true` and a nominal `decadeStart` of 1800; clients use the flag. Format percentages are of the copies that have a format, and the card says "Based on N of M" when some have none. The signed list's `signedNotesFirstLine` is the first line of the note, or null.
- The aggregates are computed in Postgres with `GROUP BY` queries scoped by library. No caching or precomputation is needed at this size.
- All five queries run against the same library scope as the list endpoints, so the isolation rules of section 7 apply unchanged.

**Frontend**
- One TanStack Query call, key `['summary']`. Any mutation that creates, edits or deletes a copy or edition invalidates it.
- Charts use the shadcn/ui `chart` component (built on Recharts), added with the shadcn CLI so they follow the theme variables in light and dark mode. Only the era column chart is a Recharts chart; the author and format cards are linked rows with CSS bars, which are real links and read as text. The generated `chart.tsx` is trimmed to the container (the tooltip and legend helpers are not used). Colour is never the only carrier of meaning: every chart has labels or values on the data itself, an `aria-label`, and the numbers are also available as text (a visually hidden table or the adjacent list).
- Each card handles loading (skeleton), empty and error states on its own; one failed section does not blank the page. Every card is a complete tab stop for keyboard users, and bar, segment and row links are real links.
- The page layout is a responsive grid: one column on a phone, two on a tablet and wider.

### 12.7 Needs attention page

A page at `/attention`, for Members and Admins (Viewers get 403 and no link), that lists books with gaps or possible problems to fix. It only reports; nothing is changed automatically.

**Checks.** Each has a key used by the API.

| Key | Shows |
|---|---|
| `no-cover` | Copies whose edition has `CoverStatus = NotFound` and which have no user photo |
| `no-year` | Copies whose edition has no `PublicationYear` |
| `no-format` | Copies whose edition has no `Format` (Hardcover, Paperback and so on). The owner holds the book, so they can set it from the edit page. |
| `signed-no-notes` | Signed copies with an empty `SignedNotes` |
| `possible-duplicates` | Copies in this library that look like one book entered twice, shown as groups. Two copies are a possible duplicate when they are **the same edition** (the same `EditionId`, so the same ISBN), or when they are copies of two edition records of which at least one has no ISBN and which share a normalized title (case, punctuation and leading "The" ignored), first author and format (a missing format matches only another missing format). **Different ISBNs never match**, so a hardcover and a paperback of one book, or two printings, are never flagged. Groups are formed by that match, and a group is listed while at least one pair in it has not been marked "Both are real" (below). |

**Behavior**
- One card per check: title, a one-line explanation, and the count. A check with nothing to fix shows "Nothing to fix". Opening a card shows 10 rows at a time (cover, title, first author, the problem) with Previous and Next to page through the rest. Each row links to the copy's edit page; `no-cover` rows also offer "Refresh cover" (section 10.4), and a duplicate group lists its copies side by side (cover, ISBN, format, year, publisher, location, tags, date added, and whether the copy has notes), each linking to its edit page, with the actions in "Resolving possible duplicates" below.
- Every check is limited to the current library and ignores trashed copies.
- **Filtering.** The page has a filter bar that applies to every card at once:
  - *Checks:* toggles to show only some of the checks (all are shown by default).
  - *Search* and every filter of the library list (author, tag, format, condition, reading status, signed, first edition, rare, location, year and acquired ranges), with the same meaning as in section 9. The library list's filter controls are reused, not rebuilt.
  - Counts on the cards always reflect the active filters. A card with no matches shows "No matches", which is different from "Nothing to fix".
  - "Clear filters" resets everything.
- **Sorting.** One sort applies to the rows in every card: title, author (sort name), publication year, or date added, ascending or descending. The default is date added, newest first, so books you just scanned come first. A duplicate group is placed by its first member in the chosen order.
- **The URL is the source of truth** (as in section 9): the toggled checks, filters, sort and each open card's page live in the query string, so a reload, a bookmark or the back button reproduces the view.
- `GET /api/attention` returns the count for every check in one request. `GET /api/attention/{check}` returns one check's rows, paged, and is called only when its card is opened. Both accept the filter parameters (same names and meaning as `GET /api/copies`), and the second also accepts the sort parameters (`title`, `author`, `publicationYear`, `dateAdded`, with a direction). All counts, filtering and sorting are done in Postgres.
- Query keys start with `['attention']` and include the filters and sort, so invalidating that prefix after any copy or edition change refreshes every cached view, and fixing an item (for example uploading a cover photo or filling in the publication year or format) removes it from its list without a reload.

**Resolving possible duplicates.** A flagged group is one of two things, and each has one action. There is no merge: when one copy is a mistake you keep the other, and when both are real there is nothing to combine.
- **Both are real** (labelled "All are real" for a group of three or more). The copies are different books or genuine separate copies (for example two copies of one paperback). It writes a `DuplicateDismissal` row for every pair in the group, shows a toast "Marked as not duplicates" with Undo for 10 seconds, and the group leaves the list. The decision survives a reload. If another matching copy is added later, only its new pairs are unreviewed, so the group returns listing every copy, and one more click reviews it again. Editing a copy so it stops matching does not remove its dismissals; they are simply not used.
- **Delete** on any copy in the group. It is the ordinary delete (section 12.8): the copy goes to the Trash, the toast offers Undo for 10 seconds, and the group leaves the list when only one copy of it remains. Compare the side-by-side details first and keep the copy with the location, tags and notes you want.
- Both actions need `CanEdit`; Viewers get 403. Dismissals are scoped to the library and kept for a copy in the Trash.
- `POST /api/attention/duplicate-dismissals` takes `{ copyIds }` (2 to 20 IDs). Every ID must be a live copy in the signed-in user's library (404 otherwise) and all of them must currently be in one possible-duplicates group (400 otherwise). It is idempotent, and it writes the activity entry in the same transaction. `DELETE /api/attention/duplicate-dismissals?copyIds=…` removes those pairs (the toast's Undo) and is also idempotent.
- The query keys `['attention']` and `['copies']` are invalidated after either action, so the card's count and the library list stay correct.

### 12.8 Trash and undo

- **Deleting is a soft delete.** `DELETE /api/copies/{id}` sets `DeletedAt` and `DeletedByUserId` and removes nothing. The copy keeps its tags, notes, flags and user photo. Editions are never deleted by users.
- **A trashed copy disappears everywhere else:** the library list, search, facets, the Summary, Needs attention, the export, the "You already own this edition" check, bulk-add duplicate detection and the cover worker. It does this through the library query filter (section 6), so no query can forget to exclude it.
- **Undo.** The "deleted" toast has an Undo button for 10 seconds that restores the copy.
- **Trash page** (`/trash`; Members and Admins). Lists trashed copies newest first, paged: title, first author, who deleted it, when, and the days left before automatic removal. Actions: **Restore**, **Delete forever** (confirmation dialog) and **Empty trash** (confirmation dialog). Viewers get 403 and no link.
- **Restore** clears `DeletedAt`; the copy returns exactly as it was. Restoring a copy that has already been restored or purged returns 404 and the page refreshes with a toast.
- **Delete forever** (by hand or automatically) removes the copy, its tag links and its user photo and signature image files through `ICoverStorage`. The edition and its shared cover stay.
- **Automatic purge.** A background service runs daily and permanently deletes copies trashed more than `TRASH_RETENTION_DAYS` ago (default 30; section 14).
- Both restoring and purging are recorded in the activity log (section 12.9).

### 12.9 Activity log

A record of changes so an Admin can see who did what and when. Visible to **Admins only**: the page `/admin/activity` and `GET /api/admin/activity`. Members and Viewers get 403 and no link.

**Recorded**
| Area | Events |
|---|---|
| Copies | added, edited (the changed field names, with old and new values for short fields), moved to Trash, restored, deleted forever (by hand; emptying the Trash is one entry with the count) |
| Bulk add | one entry per saved batch with the number of copies created, not one entry per copy |
| Editions | created manually, edited, cover refreshed |
| Tags | a tag renamed (old and new name in the details; saving the same name writes nothing), two tags merged (the number of books), a tag deleted (the number of books); recorded in the admin's library with entity type Tag |
| Duplicates | a group marked "Both are real" (the first title and the number of copies, entity type Copy) and that decision undone. Deleting one copy of a group is the ordinary Copies event. |
| Photos | a copy's own photo uploaded or removed; a copy's signature image added, replaced or removed |
| Automatic purge | one summary entry per run ("Purged 3 copies from the Trash") |
| Export | who exported, the format and the number of rows |
| Users, invitations and libraries | invitation created (or sent again), revoked or accepted; role changed; user disabled or enabled; first admin created at bootstrap; library created, renamed (old and new name in the details; saving the same name writes nothing) or deleted (recorded in the admin's own library); user moved to another library |
| Retention | each run of the retention job that removes entries, one System entry per library it removed from |

**System actions.** Automatic actions have no signed-in user: the automatic Trash purge, the activity-log retention job and the first-admin bootstrap. They are recorded with no user (`UserId` and `UserEmail` null) and shown as **System** on the page and in the user filter. Cover lookups done automatically by the cover worker are not recorded.

Not recorded: sign-ins, page views and other reads.

**Rules**
- An entry is `ActivityEntry` (section 5.2). `LibraryId` is the library the event happened in: the signed-in user's, or the library an automatic action ran for, and the page shows only the signed-in admin's library. An invitation being accepted is recorded for the invitee in the library they joined. A user's address is copied into the entry, and there is no foreign key to users, so an entry outlives the account. `Summary` is one readable line, for example "Edited copy 'Dune': Location, Tags". `Details` holds the changed field names and, for short fields only, the old and new values.
- **Never stored:** passwords, invitation tokens or hashes, anti-forgery tokens, and the text of long fields (notes, descriptions): for those, only the fact that they changed.
- The application layer writes the entry in the same database transaction as the change, so a change can never be saved without its entry and vice versa. The SPA never writes entries.
- A save that changes nothing (the form submitted unchanged) writes no entry. Names are clipped to 80 characters in a summary, and a changed value to 100.
- A bulk add saves its items one by one, so its single entry is saved last, after the copies; every other entry is saved by the same `SaveChanges` as its change (user account changes go through ASP.NET Core Identity, so they are wrapped in one transaction with their entry).
- The log is append-only: no endpoint edits or deletes entries. Only a daily background job removes entries older than `ACTIVITY_RETENTION_DAYS` (default 365; section 14).

**Page.** Newest first, paged (50 per page). The API takes `user` (a user's ID or `system`), `action`, `entityType`, `entityId`, `from` and `to` (UTC days, both included). Filters: user (including System), action type, entity type and date range (kept in the URL). Each row shows the time, the user and the summary (with the old and new value of each short field that changed), and links to the book if it still exists (or to the Trash if it is trashed). The copy detail page shows a "History" link to Admins that opens the log filtered to that copy (`/admin/activity?entityId={copyId}`). The log is not shown on the Summary page.

### 12.10 Tags page

Tags are created implicitly when a book uses them (section 5.2), and nothing removed them again, so spelling variants ("scifi", "Sci-Fi") and tags no book has any more pile up in the tag editor's suggestions and the library filter. The **Tags** page (`/admin/tags`, Admins only, in the Admin menu) lets an admin tidy them.

- **List.** Every tag of the admin's current library with the number of books that have it (books in the Trash are not counted). A search box (matches the name, ignoring case) and a sort (name, most books, fewest books) narrow and order it; both are in the URL (`?q=` and `?sort=`). The list comes from one request and is searched and sorted in the browser. A tag's name links to the library filtered by that tag. Loading, empty ("no tags yet"), no-match and error states are shown.
- **Rename.** Inline: the name turns into a form with Save and Cancel. The rules are the tag's own (required, at most 50 characters, spaces collapsed). A name another tag already has, ignoring case and spacing, is refused (400 on `name`) with a message that points to Merge; a change of case or spacing alone is allowed. Saving the same name changes nothing and writes no activity entry. Every book shows the new name straight away, because books store the tag, not its name.
- **Merge.** A dialog asks which other tag to merge into and explains the effect. Every book that had the first tag gets the second (a book that had both keeps one), then the first tag is deleted. Books in the Trash are moved too. It cannot be undone.
- **Delete.** After a confirmation that says how many books lose the tag. The tag is taken off every book, Trash included; the books stay.
- **Books are touched.** Merging and deleting update the `UpdatedAt` (and so the version) of every book they change, so an edit form opened before the change is refused as stale (409) instead of bringing the old tag back.
- **Scope.** Tags belong to a library, so the page and the API see only the admin's own library; a tag id from another library is a 404. Members cannot rename, merge or delete tags (they still add tags to a book freely, section 5.2).
- Each change is recorded in the activity log (section 12.9) in the same transaction as the change. Merge and delete move many rows with set-based statements, so they run in one database transaction together with their entry.

## 13. Export

- **JSON:** one document with `exportedAt`, `schemaVersion`, and an array of copies each embedding its edition, authors and tags.
- **CSV:** one row per copy with flattened columns; multiple authors and tags joined with `;`. Correct CSV escaping, UTF-8 with BOM for spreadsheet compatibility.
- Exports are always scoped to the current library. The client triggers a normal download of the API response. A "current filters only" option passes the same filter parameters as the list endpoint.
- The file type is chosen with `fileFormat` (`Json` or `Csv`), not `format`: `format` is the list's book-format filter, which export also accepts.

## 14. Configuration (`.env`)

Loaded locally with DotNetEnv and passed through `env_file` in Docker Compose. `.env` is git-ignored; `.env.example` is committed with placeholders and comments. The frontend has **no secrets and no build-time environment variables**; it calls relative `/api` URLs.

| Variable | Required | Purpose |
|---|---|---|
| `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` | Yes | Postgres connection |
| `POSTGRES_HOST`, `POSTGRES_PORT` | No | Postgres server location (default `localhost`, `5432`) |
| `DATABASE_CONNECTION` | No | Full connection string override; otherwise built from the `POSTGRES_*` values |
| `ADMIN_EMAIL`, `ADMIN_INITIAL_PASSWORD` | First run | Bootstrap admin |
| `APP_BASE_URL` | Yes | Used to build invitation links |
| `OPENLIBRARY_USER_AGENT` | Yes | Descriptive user agent with contact info |
| `GOOGLE_BOOKS_API_KEY` | No | Enables the fallback metadata provider and the Google Books cover step |
| `LIBRARYTHING_DEV_KEY` | No | Enables the optional LibraryThing cover step (free developer key) |
| `TRASH_RETENTION_DAYS` | No | Days a deleted copy stays in the Trash before it is removed for good (default `30`) |
| `ACTIVITY_RETENTION_DAYS` | No | Days activity log entries are kept (default `365`) |
| `COVERS_PATH` | No | Cover storage directory (default `/data/covers`) |

Secrets are never logged and never committed. The app fails fast at startup with a clear message when a required variable is missing.

## 15. Deployment and Development Workflow

### 15.1 Docker Compose (production-like, local)
- Services: `app` only (ASP.NET Core serving the API and the compiled SPA; non-root user). Postgres is an existing external server (`192.168.1.76:5432`, database `verso`, user `verso_app`), not a Compose service; the app reaches it through `POSTGRES_HOST` and `POSTGRES_PORT`. The `verso_app` role must be able to create tables, and `pg_trgm` must be installable by it or pre-created by a superuser.
- Multi-stage Dockerfile: (1) a Node stage builds `client/` with Vite; (2) a .NET SDK stage publishes the API; (3) the runtime stage copies the published API and the SPA build output into `wwwroot`.
- Volumes: `covers` for images. Health check on `app` (`/healthz`).
- Migrations run through an explicit command or a startup step that is safe to run repeatedly.
- HTTPS is expected to be terminated by a reverse proxy when exposed beyond localhost. The app must honor forwarded headers.
- Document backup in the README: `pg_dump` for the database and a copy of the covers volume.

### 15.2 Local development
- Use the same external Postgres server (configured in `.env`), run the API with `dotnet watch`, and the SPA with the Vite dev server (`npm run dev`). Vite proxies `/api` to the API, so the browser sees a single origin and cookies and anti-forgery behave as in production.
- A script or `npm` command regenerates the API client from the OpenAPI document. The generated client is committed, and a CI/test check fails if it is out of date.

## 16. Non-Functional Requirements

- **Performance:** library page loads and search results return in under 1 second for 10,000 copies; ISBN lookup completes within about 5 seconds or fails gracefully. The SPA's initial JavaScript bundle is kept small with route-level code splitting.
- **Security:** parameterized queries only (via EF Core); React's default output escaping is never bypassed (no `dangerouslySetInnerHTML` on user data); anti-forgery on mutating requests; secure cookie settings; strict Content-Security-Policy and security headers; validate and sanitize uploads; no secrets in logs.
- **Reliability:** all multi-step writes are transactional; provider failures never corrupt data.
- **Observability:** structured logging, request logging, and a `/healthz` endpoint. The SPA has a top-level error boundary that shows a friendly message and logs to the console.
- **Accessibility:** WCAG 2.1 AA target for login, browse, add and edit flows; keyboard navigation and visible focus throughout.
- **Browser support:** current evergreen browsers.

## 17. Testing Strategy

**Backend**
- *Domain tests:* `Isbn` parsing and checksum, invariants (signed notes, year ranges), tag normalization.
- *Application tests:* lookup flow (catalog hit, primary success, fallback used, both fail), invitation lifecycle (create, accept, expire, revoke, single-use), with providers faked. Cover resolution: steps run in order, the first valid image wins, a step is skipped when its key or identifier is missing, undersized or 1×1 images count as a miss, `OtherEdition` is flagged, `NotFound` is not retried within 7 days, and editions left `Pending` are re-queued on startup.
- *Integration tests:* real Postgres through Testcontainers covering migrations, search (full-text and fuzzy), library-scoping query filters and the unique-ISBN constraint, plus HTTP-level tests of the API (auth required, anti-forgery enforced, problem-details shape). Provider clients are tested against recorded HTTP fixtures, never live APIs. That includes cover downloads: tests cover a redirect to a disallowed host, an oversized body, a non-image response, and a private-address URL.
- *Isolation test:* with two libraries seeded, verify that no query or endpoint returns the other library's copies. This includes `/api/summary`.
- *Summary tests:* with seeded data, verify each aggregate: oldest and newest ordering and tie-breaking, editions with no year excluded, two copies of one edition listed once, author ranking counting only Role = Author, the pre-1900 bucket, empty decades between the first and last as zero, format counts, and signed count and recent list.
- *Authorization tests:* for each role (Viewer, Member, Admin), every endpoint returns the expected status. Viewers get 403 on every change, on ISBN lookup and on the export, and succeed on other reads. Members get 403 on `/api/admin/*`, including the activity log. Viewers get 403 on `/api/attention` and every `/api/trash` endpoint. A role change or a disabled account takes effect on the user's next request. The last remaining admin cannot be demoted or disabled. Moving a user takes effect on their next request, an invited user joins the inviting admin's library, and Members and Viewers get 403 on every library endpoint.

- *Trash tests:* deleting sets `DeletedAt` and removes nothing; a trashed copy is absent from the list, search, facets, Summary, export, Needs attention, the "already owned" check and the cover worker; restore returns it intact (tags, notes, flags, user photo); restoring a purged copy returns 404; the purge job removes only copies older than the retention period, and also removes their user photo files.
- *Needs attention tests:* with seeded data, each check returns exactly the expected copies, ignores trashed copies and other libraries, `possible-duplicates` flags two copies of one edition and no-ISBN edition records that match on title, first author and format, and never flags editions with different ISBNs (a hardcover and a paperback of one book) or a missing format against a set one, a group stays listed until every pair is dismissed, dismissing a group removes it and a new matching copy brings it back, dismissals are idempotent, 400 for copies that are not one group, 404 for another library's copy, and are removed with a copy deleted forever or purged but kept for a copy in the Trash, Viewers get 403, each decision writes one entry, counts match the rows, and the filters narrow both the counts and the rows and the sort orders the rows as requested (duplicate groups by their first member).
- *Activity log tests:* each recorded event writes one entry in the same transaction (a failed change leaves no entry); a bulk add writes one entry; automatic actions (the purge, the retention job, the bootstrap) are recorded as System with no user; entries never contain passwords, tokens or long text; the retention job removes only old entries; there is no way to edit or delete an entry through the API.
- *Tag management tests:* the list counts books without the Trash; rename changes the tag on every book and allows a case-only change but refuses a taken name; merge moves the books (including trashed ones), keeps one tag on a book that had both and removes the source; delete takes the tag off every book; changed books get a new version; another library's tags are 404; each change writes one entry.


**Frontend**
- *Component and hook tests* (Vitest, React Testing Library, MSW): edit controls hidden for Viewers and shown for Members, admin pages (including the activity log) hidden from Members, Needs attention and Trash hidden from Viewers, the delete toast with Undo, Trash restore and delete-forever confirmations, Needs attention empty, populated and "No matches" cards, the duplicate group's side-by-side copies with Both are real and Delete (each with Undo), and its filters and sort driving the URL, library list states (loading, empty, error, results), filters driving URL and query, book form validation and signed-notes behavior, bulk-add progress, the cover placeholder, the "Cover from another edition" badge, cover polling that stops once the status leaves `Pending`, the Summary page's loading, empty and per-card error states, 401 handling.
- *End-to-end tests* (Playwright, against the Compose stack with seeded data): login, accept invite, add by ISBN (provider stubbed), manual add, edit with signed note, search and filter, delete, export, the Summary page on seeded data (clicking an era bar opens the library filtered to that decade), delete then Undo, delete then restore from the Trash, fixing a Needs attention item, resolving a duplicate group (Both are real, then add a matching copy and see it return; and Delete), and a scan session driven by simulated scanner keystrokes (digits typed in quick succession, then Enter). Unit tests cover `normalizeScan` (13, 18 and 10-character inputs, hyphens, bad check digits, non-book barcodes).

## 18. Acceptance Criteria (v1)

1. On a fresh `docker compose up`, the app starts, migrates the database, creates the admin from environment variables, and serves the SPA at the root URL.
2. The admin can log in, create an invitation with a chosen role, and a second account can be created only via that link; an expired, revoked or reused link is rejected.
3. Entering a valid ISBN returns a prefilled preview (title, authors, publisher, year, pages, description) in under 5 seconds when a provider has it, with the cover appearing in the preview shortly afterwards (section 10.3), and the user can save it as a copy.
4. When both providers fail, the user can still add the book manually.
5. Looking up an ISBN already in the catalog makes no external calls.
6. A copy can be marked signed with an optional context note; signed books show a badge and can be filtered.
7. Two copies of the same edition can exist and are shown distinctly.
8. Search matches on title, author and ISBN, tolerates a minor typo, and combines with filters and sorting. The state is in the URL, so reload and back/forward reproduce the same view.
9. Editing a copy updates the library view without a full page reload.
10. Pasting ten ISBNs into bulk add shows progress and a result for each, and creates copies for those confirmed.
11. JSON and CSV exports open correctly and contain all copy and edition fields.
12. With two libraries in the database, neither user can see or modify the other's copies through any endpoint.
13. An expired session sends the user to `/login` and returns them to the page they were on after signing in.
14. State-changing requests without a valid anti-forgery header are rejected.
15. Deep links and page reloads work on every route.
16. Database and cover data survive `docker compose down` and `up`.
17. `dotnet test`, the frontend unit tests and the Playwright suite all pass; the generated API client is up to date.
18. With a HID-mode handheld scanner set to send Enter, scanning a book on `/books/bulk` over plain `http://localhost` adds a row, looks it up, and plays a distinct tone for success, already owned, and not found.
19. A scan that includes the 5-digit price add-on (18 digits) resolves to the same ISBN-13 as one without it, and non-book barcodes are rejected with a clear message.
20. Scanning the same book twice a few seconds apart sets quantity to 2; saving creates two separate copies. Scanning twice within one second adds only one.
21. Refreshing the page mid-session restores the queue and session defaults; saving applies the defaults to every created copy and reports per-item results.
22. When Open Library has no cover for an ISBN but a later step in the chain does, the edition gets that cover and its source is shown on the copy detail page.
23. A cover taken from a different edition of the same work carries the "Cover from another edition" label and can be replaced by a user photo or a later refresh.
24. A 1×1 image, or any image under 100 px on a side, is never stored as a cover.
25. When no source has a cover, cards show the generated placeholder. The edition is not retried automatically for 7 days, and "Find missing covers" or "Refresh cover" retries it on demand.
26. Scanning a shelf of books never delays a row becoming "Found", and the cover worker spaces external requests at least 500 ms apart.
27. The cover chain never calls a paid service, and skips any step whose key is not configured.
28. A cover URL that redirects to a host outside the allowlist, or to a private address, is rejected.
29. `/summary` shows the five oldest and five newest editions by publication year, the ten authors with the most copies, copies per decade, the format mix, and the signed count with recent signed copies. All of it comes from one `GET /api/summary` request and reflects only the current library.
30. Two copies of the same edition count twice in the author, era and format figures and once in the oldest and newest lists.
31. Editions with no publication year are excluded from the oldest, newest and era sections, and those sections say "Based on N of M".
32. Clicking an author, an era bar, a format segment or "View all signed" opens the library list with the matching filter applied, and the count there matches the figure on the Summary page.
33. After adding, editing or deleting a copy, the Summary page shows the new figures without a manual reload. An empty library shows an empty state with a link to add a book.
34. A person invited as a Member or a Viewer signs in and sees the same books as the admin. No separate library is created for them.
35. A Viewer can browse, search, open details and see the Summary, but every control that changes data, and the Export link, is hidden or disabled, and direct API calls that change data, look up an ISBN or export return 403.
36. A Member can add, edit and delete books and look up ISBNs, but sees no admin pages and gets 403 on admin endpoints.
37. An admin can choose Admin, Member or Viewer when inviting and can change a user's role later. The change applies on that user's next request, without signing in again.
38. The last remaining admin cannot be demoted, disabled or deleted.
39. Deleting a copy removes it from the library list, search, the Summary, the export and the "already owned" check, and shows a toast with Undo. Clicking Undo within 10 seconds restores it with all its fields, tags, notes and photo.
40. The Trash page lists deleted copies with who deleted them, when, and the days left. Members and Admins can restore a copy or delete it forever; Viewers cannot see the page and get 403 from its endpoints. A copy trashed longer than `TRASH_RETENTION_DAYS` is removed automatically along with its photo file.
41. The Needs attention page shows a count for each check (no cover, no year, no format, signed without notes, possible duplicates) and lists the matching books. Adding a publication year to a listed book removes it from that list without a page reload. Viewers get 403.
42. The activity log is visible to Admins only. It records who and when for copy changes, bulk adds (one entry per batch), edition changes, exports, trash restores and purges, and user and invitation actions, and each entry is written in the same transaction as its change. Automatic actions (purge, retention, bootstrap) appear as System.
43. Activity entries never contain passwords, invitation tokens or the text of long fields, no endpoint can edit or delete an entry, and entries older than `ACTIVITY_RETENTION_DAYS` are removed automatically.
44. On the Needs attention page, the check toggles and the search, author, tag, location and signed filters narrow every card and its count together, and sorting by title, author, publication year or date added reorders the rows. The filters and sort are kept in the URL, so a reload shows the same view. A card with no matches reads "No matches", not "Nothing to fix".
45. A signed book can have an optional picture of its signature page. Members and Admins add, replace and remove it on the book's page, and everyone in the library, Viewers included, can see it and open it full size. A book that is not signed cannot have one, and cannot be marked not signed until the picture is removed. The picture is separate from the cover, stays with the book in the Trash, is deleted when the book is deleted forever, and is part of the export.
46. An admin can rename, merge and delete the library's tags on the Tags page. A rename or merge shows on every affected book at once, a name another tag has is refused, a merge leaves a book that had both tags with one, a delete takes the tag off every book and leaves the books, and each change is in the activity log. Members and Viewers get 403 from the endpoints.
47. An admin can send an invitation again from the invitations list when its link was lost, expired or was revoked: a new link is created for the same email, role and library, the old link stops working, and the new link is shown once. An invitation that was accepted cannot be sent again.
48. The possible-duplicates check flags only the same edition owned more than once (and no-ISBN edition records that match on title, first author and format). A hardcover and a paperback of one book, or any two editions with different ISBNs, are never flagged.
49. On a flagged group, "Both are real" removes it from the list (toast with Undo for 10 seconds) and it stays gone after a reload; adding another matching copy brings the group back; "Delete" on one copy sends it to the Trash with Undo and ends the group when one copy is left. There is no merge action. Viewers get 403, a decision is removed with a copy deleted forever, and each decision is in the activity log.

## 19. Learning Notes for the Developer (new to React)

You already know several languages, so the goal is the React mental model, not the syntax. A suggested path, roughly two to three weeks of evenings before you read the generated code comfortably:

### 19.1 Mental model, for a C# developer
- A **component** is a function that takes **props** (its parameters) and returns UI. It re-runs when its inputs or state change.
- **State** (`useState`) is a variable React remembers between runs. Changing it triggers a re-render. Treat state as immutable: replace objects and arrays, don't mutate them.
- **UI = function of state.** You never "update the DOM"; you change state and the screen follows. This is the idea that resolves most "how do I update part of the page" confusion.
- **Hooks** are functions starting with `use` that must be called at the top level of a component, in the same order every render.
- **`useEffect` is for synchronizing with things outside React** (a timer, a browser API). It is *not* for fetching data or deriving values. In this project, data fetching is TanStack Query's job.
- **Keys** on list items tell React which item is which. Use stable IDs, not array indexes.
- **TypeScript** gives you the compile-time safety you're used to; props and API types are checked, and the generated client means the API's types match the C# DTOs.

### 19.2 Resources (check that links are current)
1. **react.dev "Learn React"** (the official tutorial and guides). Start here. Do the tic-tac-toe tutorial, then "Thinking in React", "Managing State" and "Escape Hatches".
2. **react.dev: "You Might Not Need an Effect"**, the single most useful page for avoiding the usual React mistakes.
3. **TypeScript Handbook** (typescriptlang.org/docs), for a quick refresher on generics, unions and narrowing, plus the React-specific "React TypeScript Cheatsheet" community guide.
4. **TanStack Query docs** (tanstack.com/query), especially "Important Defaults", "Queries", "Mutations" and "Query Invalidation". TkDodo's "Practical React Query" blog series explains the patterns this project uses.
5. **React Router docs** (reactrouter.com), for the router in library/SPA mode, search params and protected routes.
6. **Tailwind CSS docs** (tailwindcss.com/docs) and **shadcn/ui docs** (ui.shadcn.com), covering installation for Vite, components, theming and the CLI.
7. **React Hook Form** (react-hook-form.com) and **Zod** (zod.dev), for the forms pattern used here.
8. **Vite guide** (vite.dev/guide), for how the dev server, proxy and build work.
9. **Testing Library** (testing-library.com) and **Playwright** (playwright.dev), for the test approach: test behavior the way a user sees it, not implementation details.
10. Optional: a paid structured course if you prefer video. Choose one that teaches current React (function components and hooks, not classes).

### 19.3 How to learn from this codebase
- Read one feature end to end: the library page. Follow the route component, its query hook, the generated API call, and the card component.
- Ask Claude Code to explain any pattern the first time it appears. `docs/learning-react.md` should capture those explanations, linked to the files where they occur.
- Make small changes yourself (add a field to the card, add a filter) before asking for larger ones. The URL-driven filter flow is a good first exercise.
- If a React behavior surprises you, suspect state, effects or keys first.

## 20. Open Items to Revisit

- Whether edition corrections should become per-library overrides, and when (section 5.4).
- Whether to add email delivery for invitations.
- Whether to add Postgres row-level security when the second library goes live.
- Which free dashboard template or shadcn blocks to use for the shell; choose at implementation start.
- Series support and import from existing lists, if you have one.
- Currency handling beyond a single default currency.
- Whether to add camera-based scanning (and an installable PWA) once the core works; it requires HTTPS (section 8.6).
- A quick "Do I already own this?" scan mode for use in a bookstore, which would need phone access outside the home network.
- Once the library is loaded, measure how many of your books each cover source finds, and decide whether a paid source (for example ISBNdb) is worth adding later (section 10.2).
- Summary page era: it uses the edition's publication year (the printing). Showing the era of the *work* would need the original publication year from Open Library's work record, stored on the edition (section 12.6).
- More Summary cards if wanted: books added over time, and a data-completeness list. Missing location and missing tags were left out of Needs attention on purpose; add them as checks (`no-location`, `no-tags`) if you later want them.
- Roles apply to the one library a user belongs to. If one person should belong to several libraries, move the role onto `LibraryMembership` so one person can be an Admin in one library and a Viewer in another (section 5.1).
- Possible duplicates: when you add a second copy of an edition on purpose ("You already own this edition", or bulk add's "Add another copy"), the pair is still flagged until you click "Both are real". The add flow could record the dismissal itself, since you already said it was intentional. Left out of v1 to keep the add flow simple. A merge action (combine two copies' tags and notes) was considered and left out, because each resolution is either "both real" or "delete one".
- Whether Members should be able to delete forever from the Trash, or only Admins. v1 lets both, since both can already delete.
- Reading status, rating and notes are one value per copy, shared by everyone in the library. Per-person values need a table keyed by user and copy (section 5.4).
