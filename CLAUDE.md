# CLAUDE.md: Verso (Book Library Inventory)

Read `docs/SPEC.md` first. It is the source of truth for scope, domain model, API and acceptance criteria. If this file and the spec disagree, the spec wins; flag the conflict instead of choosing silently.

The project is named **Verso**: use `Verso` for the solution (`Verso.sln`), project names, root namespaces, Docker Compose project and image names, and the UI title.

## About the developer
Experienced C#/.NET developer, solo maintainer, **new to React**. Favor boring, well-documented patterns, few dependencies, and code that is easy to read and explain. Prefer generated code over hand-written glue. Do not add libraries that are not in the spec without saying why and getting agreement.

## Stack
- **Backend:** C# on the current .NET LTS (.NET 10; verify), ASP.NET Core Web API, EF Core (Npgsql) with migrations, ASP.NET Core Identity (cookie auth, invite-only)
- **Frontend:** React, strict TypeScript, Vite, Tailwind CSS, shadcn/ui, React Router, TanStack Query, React Hook Form + Zod, generated API client
- **Tests:** xUnit and Testcontainers (real Postgres); Vitest, React Testing Library, MSW; Playwright
- **Deployment:** Docker Compose; multi-stage Dockerfile builds the SPA and serves it from the API

## Backend architecture rules
- Solution layout and dependency direction are defined in docs/SPEC.md section 4. Domain has no dependencies on other projects, EF Core, ASP.NET or HTTP.
- Domain logic lives in entities, value objects and domain services. Keep API endpoints thin: bind, call an application use case, return a DTO.
- Use cases are explicit command/query handlers in the Application project. Repository and provider interfaces are defined in Domain or Application and implemented in Infrastructure.
- Enforce invariants in the domain (private setters, factory methods, validating constructors), not only in the API or UI.
- `Edition` is a shared catalog and is not library-scoped. `Copy` and `Tag` are library-scoped. Never query library-scoped data without a `LibraryId`. Use the EF Core global query filter and write the isolation tests described in docs/SPEC.md section 17.
- A user belongs to exactly **one library** at a time through a `LibraryMembership`, and the current library for a request comes from that membership (checked on every request, so a move takes effect on the next one). Admins can create libraries and move users between them (docs/SPEC.md 5.1 and 7). Do not build a library switcher, people in several libraries at once, or per-library edition overrides.
- **Roles** are `Admin`, `Member` and `Viewer` (docs/SPEC.md section 7). Enforce them in the API with two policies, `CanEdit` (Member or Admin) and `CanAdmin` (Admin). Everything that changes data, ISBN lookup, the export, `GET /api/attention` and the Trash endpoints require `CanEdit`; `/api/admin/*` requires `CanAdmin`. Viewers get 403 on all of those. The UI hiding controls is a courtesy, not the protection. A role change or a disabled account must take effect on the user's next request.
- **Deleting a copy is a soft delete** (`DeletedAt`, `DeletedByUserId`). The `Copy` global query filter excludes trashed copies; only the Trash queries bypass it, and they still scope by library. Never hard-delete a copy except from the Trash's delete-forever action and the automatic purge (`TRASH_RETENTION_DAYS`), which also remove the user photo file (docs/SPEC.md 12.8).
- **Activity log:** every event listed in docs/SPEC.md 12.9 writes one `ActivityEntry` from the Application layer, in the same transaction as the change. Automatic actions (purge, retention job, bootstrap) have no user and are recorded as System (null `UserId`). Never store passwords, tokens, hashes or the text of long fields. The log is append-only: no code path edits or deletes an entry except the retention job.
- **Possible duplicates** (docs/SPEC.md 12.7): the check flags the same edition owned twice, or no-ISBN edition records that match on normalized title, first author and format. Different ISBNs never match, so a hardcover and a paperback are not flagged. Update the existing match key and its migration to follow this rule. "Both are real" writes `DuplicateDismissal` rows (one per pair, `CopyAId` < `CopyBId`) through `POST /api/attention/duplicate-dismissals`, and there is no merge. Both actions need `CanEdit` and write an activity entry in the same transaction.
- Never return EF entities from endpoints; return explicit DTOs.
- API conventions (problem details, pagination shape, concurrency, status codes) are in docs/SPEC.md section 11. Follow them exactly so the generated client stays predictable.
- The API returns 401/403 status codes and never redirects to a login page.
- State-changing requests require the anti-forgery header. Test that missing or invalid tokens are rejected.

## Frontend rules (important; read carefully)
1. **Server data comes only from TanStack Query.** No `useEffect` that fetches data, no copying server data into `useState`, no Redux, Zustand or React Context for server state.
2. **Never hand-write API types or fetch calls for endpoints.** Use the generated client in `client/src/api/generated/`. Never edit generated files; regenerate them. If the generated output is wrong, fix the backend's OpenAPI annotations.
3. **View state lives in the URL** (search, filters, sort, page, view mode). The Query key derives from the URL values. Ephemeral UI state uses `useState`.
4. **Query keys** follow one convention (docs/SPEC.md 12.3). Mutations invalidate keys; do not update the cache by hand unless there is a clear reason, and explain it in a comment.
5. **Forms:** React Hook Form with a Zod schema per form. Map server validation errors (problem details `errors`) back onto fields.
6. **`useEffect` is only for synchronizing with things outside React** (browser APIs, timers, subscriptions). If you reach for it to derive a value or react to a prop change, stop and restructure instead.
7. **Strict TypeScript:** no `any`, no non-null assertions without a comment, no ts-ignore. Fix types properly.
8. **ESLint:** `eslint-plugin-react-hooks` rules are errors. The React Compiler is enabled, so do not add `useMemo`, `useCallback` or `React.memo` unless a measured problem justifies it.
9. **Components:** small, function components, feature-folder layout (docs/SPEC.md 12.2). Shared UI goes in `components/shared`; shadcn primitives in `components/ui`.
10. **shadcn/ui:** add components with the shadcn CLI. They are owned by the repo and may be edited. Do not introduce another component library.
11. **Theming:** all colors, radii and fonts come from the CSS variables in `client/src/styles`. No hard-coded hex colors or one-off font stacks in components. Dark mode must work. The one exception is the fixed-colour logo files in `client/public/` (docs/SPEC.md 12.5), which are not recoloured or redrawn.
12. **Every data-driven screen handles loading, empty and error states.** Destructive actions use a confirmation dialog.
13. **Accessibility:** use semantic HTML and shadcn/Radix primitives; every input has a label; keyboard navigation and visible focus must work; images have alt text.
14. **Security:** never use `dangerouslySetInnerHTML` with user or provider data. No secrets or build-time env vars in the frontend; call relative `/api` URLs.
15. **Restyling from a downloaded or purchased HTML template (future):** extract the template's colors, fonts, radii and spacing into the theme variables first; rebuild one screen at a time from shadcn components in that style; do not copy markup 1:1; do not carry over jQuery or template JavaScript; replace fonts, icons and demo images unless their license allows reuse. Treat Next.js- or Astro-specific templates as design reference, not drop-in code. Only add purchased blocks that are plain React and work in a Vite SPA.
16. **Scanner input (docs/SPEC.md 8.5):** all ISBN parsing and validation lives in one pure, unit-tested function, `normalizeScan`, in `features/bulk-add/`, used identically by scanned, typed and pasted input. The scan input is an ordinary controlled `<input>` kept focused with a ref (refocus after actions unless the user is in another field or a dialog is open); do not attach global key listeners. Audio cues use the Web Audio API with a persisted mute toggle, with no audio files. Session queue state is persisted to local storage and rebuilt by re-running lookups. Do not add camera code in v1.
17. **Roles in the UI:** read the user's role from the `['auth', 'me']` query. Hide or disable every control that changes data for Viewers, hide the Export, Needs attention and Trash links from Viewers, and hide `/admin/*` from non-admins. Redirect Viewers away from `/books/new`, `/books/bulk`, `/books/:copyId/edit`, `/export`, `/attention` and `/trash` with a toast. The API still enforces everything.
18. **Delete and undo:** deleting a copy shows a toast with an Undo button for 10 seconds that calls the restore endpoint. Needs attention, Trash and the Summary invalidate their query keys (`['attention']`, `['trash']`, `['summary']`) when copies change (docs/SPEC.md 12.3, 12.6 to 12.8). A duplicate group's "Both are real" and "Delete" actions also show an Undo toast and invalidate `['attention']` and `['copies']` (12.7).

## Teaching the developer React
- When a React idiom first appears (a custom hook, a query key, a controlled form field, a route loader, a Suspense boundary), add a short comment explaining *why*, not just what.
- Maintain `docs/learning-react.md`: for each concept introduced, a 2–5 line explanation in C#-developer terms, a link to the relevant react.dev or library docs page, and the path of the file that demonstrates it. Update it as part of the same change that introduces the concept.
- In each slice summary, list the new React concepts used so the developer knows what to read.

## Conventions (backend)
- Nullable reference types on; warnings as errors for new code. Async all the way down with `CancellationToken` passed through.
- Use `TimeProvider` for time; never call `DateTime.UtcNow` in domain or application code.
- Money is `decimal` with a currency code, never `double`.
- Prefer small, named types for concepts (`Isbn`, `Money`) over primitives.
- Structured logging. Never log secrets, passwords, tokens or full invitation links.

## Configuration and secrets
- All configuration comes from environment variables (DotNetEnv locally, `env_file` in Compose). See docs/SPEC.md section 14 for the list.
- Maintain `.env.example` whenever a variable is added. `.env` stays in `.gitignore`. Never commit real values.
- Fail fast at startup with a clear message if a required variable is missing.

## Database
- Every schema change is an EF Core migration. Do not edit applied migrations.
- Search uses a generated `tsvector` column with a GIN index and `pg_trgm` indexes (docs/SPEC.md section 6). Enable the extension in a migration.
- Primary keys are application-generated UUIDs. Timestamps are `timestamptz` (UTC).

## External APIs
- Providers sit behind `IBookMetadataProvider`. The Open Library client sends the `User-Agent` from configuration. Fall back to Google Books only if a key is configured.
- Apply timeout, one retry and a circuit breaker. Cache not-found results for 24 hours. See docs/SPEC.md section 8.
- Tests must never call live provider APIs. Use recorded HTTP fixtures.

## Security checklist (check on every feature)
- Anti-forgery header required on every state-changing request.
- Every endpoint requires authentication except login, accept-invite (and token check) and `/healthz`. Role rules are in the backend architecture rules above: `CanEdit` for changes, ISBN lookup, export, Needs attention and Trash; `CanAdmin` for `/api/admin/*`. Test each role against every endpoint.
- Validate uploads by content (decode the image), type and size. Store under opaque IDs.
- Invitation tokens are random, single-use, expiring and stored only as hashes.
- Cookie flags and security headers (including a Content-Security-Policy) are set as specified.

## Testing
- Write tests alongside each feature, not at the end. Cover the cases in docs/SPEC.md section 17.
- Backend integration tests use Testcontainers with a real Postgres instance, not an in-memory substitute.
- Frontend tests assert behavior the way a user sees it (roles, labels, text), and mock the network with MSW.
- Before declaring any task done, run `dotnet build`, `dotnet test`, the frontend lint, type-check and unit tests, and (when the stack is up) the relevant Playwright tests. Fix failures; do not skip or delete tests to get green.
- The generated API client must be current. If the OpenAPI document changed, regenerate and commit.

## Working method
1. Build in vertical slices, running tests after each: (a) solution and `client/` skeleton, Docker Compose, config loading, health check, SPA served by the API; (b) Postgres schema and migrations; (c) Identity, cookie auth, anti-forgery, admin bootstrap, the one library and its memberships, the Admin/Member/Viewer roles with the `CanEdit` and `CanAdmin` policies, invitations with a chosen role, and the login and accept-invite screens; (d) Edition/Copy CRUD with manual entry, including the library page and book form, with soft delete (`DeletedAt` and the query filter) and the activity-log writer in place from the start, so later slices do not have to retrofit them; (e) ISBN lookup, providers, catalog cache, and the add-by-ISBN flow; (f) covers; (g) search, filters and sort with URL state; (h) bulk add with the handheld-scanner session queue (`/books/bulk`), including `POST /api/copies/batch` and the README "Scanner setup" section; (i) export; (j) Summary page (docs/SPEC.md 12.6); (k) Needs attention page (including the duplicate-resolution actions and the `duplicate_dismissals` table), Trash page with undo and automatic purge, and the activity log page with its retention job (12.7 to 12.9); (l) admin screens (users, role changes, invitations), hardening, README, backup notes.
2. After each slice, summarize what was built and how to verify it, list the new React concepts used, and note any deviation from docs/SPEC.md.
3. If a requirement is ambiguous, pick the simplest option consistent with docs/SPEC.md, note the assumption in the summary, and keep going rather than stopping, unless the choice is hard to reverse (schema, auth model, public routes, API shape).
4. Keep `README.md` current with setup, local development (Postgres from Compose, `dotnet watch`, Vite dev server), `docker compose up`, environment variables, regenerating the API client, running tests, and backup/restore commands.
5. At the start of the UI work, propose the app shell choice (free Vite-based shadcn dashboard template or shadcn sidebar blocks) with a one-paragraph rationale before building.
6. When changes are made to the features of the application, ensure that the spec.md file is kept up to date with the request.

## Out of scope for v1 (do not build)
A library switcher or one person in several libraries, roles beyond Admin/Member/Viewer, per-person reading status, rating and notes, per-library edition overrides, external sign-in, email delivery, row-level security, rate limiting, series, loan tracking, wishlist, camera-based barcode scanning and PWA, import, cloud storage, purchased templates or blocks.
