# Learning React in Verso

Short notes on each React concept the first time it appears in this codebase, written for a C# developer.
Each entry links to the official docs and to the file that shows it. New entries are added in the same
change that introduces the concept. Start with docs/SPEC.md section 19 for the overall reading path.

## Slice (a): skeleton

### Components and JSX
A component is a plain function that returns markup (JSX). Think of it as a Razor partial view whose
parameters are its *props*. React calls the function again whenever its inputs change and updates the page
to match the new output: you never edit the DOM yourself.
- Docs: https://react.dev/learn/your-first-component
- Example: `client/src/routes/LibraryPage.tsx`

### The entry point and StrictMode
`main.tsx` is the `Program.cs` of the client: it finds the `#root` element in `index.html` and renders the
root component into it. `<StrictMode>` renders everything twice in development only, which exposes code
that wrongly depends on running exactly once.
- Docs: https://react.dev/reference/react/StrictMode
- Example: `client/src/main.tsx`

### Providers
A provider component makes a shared service available to every component below it in the tree, much like
registering a singleton in ASP.NET Core's DI container. Verso has two at the root: the TanStack Query
client (server data cache) and the router.
- Docs: https://react.dev/learn/passing-data-deeply-with-context
- Example: `client/src/app/App.tsx`

### TanStack Query's QueryClient
TanStack Query is the only place server data lives. The `QueryClient` is its cache, keyed by *query keys*
(arrays such as `['copies', 'list', filters]`). Components ask for data through hooks; the cache decides
when to fetch, refetch or reuse. There are no hand-written "load data" effects. Hooks arrive with the first
endpoints.
- Docs: https://tanstack.com/query/latest/docs/framework/react/guides/important-defaults
- Example: `client/src/app/query-client.ts`

### Routes, layouts and `<Outlet />`
The route table maps URLs to components, like ASP.NET Core endpoint routing does for controllers. A parent
route renders a layout, and `<Outlet />` marks where the matched child page goes (a Razor `_Layout` with
`@RenderBody()`). `<Link>` changes the URL without reloading the page.
- Docs: https://reactrouter.com/start/data/routing
- Examples: `client/src/app/routes.tsx`, `client/src/app/shell/AppShell.tsx`, `client/src/routes/NotFoundPage.tsx`

### Lazy routes (code splitting)
`lazy` on a route loads that page's JavaScript only when it is first visited, so the initial download stays
small. Vite turns each lazily imported page into its own file under `dist/assets`.
- Docs: https://reactrouter.com/start/data/route-object#lazy
- Example: `client/src/app/routes.tsx`

### Error boundaries
An error boundary catches exceptions thrown while rendering the components below it and shows fallback UI
instead of a blank page, like an exception-handling middleware. React Router provides one per route through
`errorElement`; `useRouteError()` reads the error.
- Docs: https://reactrouter.com/start/data/route-object#errorelement
- Example: `client/src/routes/RouteErrorPage.tsx`

### Hooks and `useEffect`
Hooks are functions starting with `use` that give a component access to React features. They must be
called at the top level of the component, in the same order every time. `useEffect` runs code *after*
rendering to sync with something outside React (here, writing to the console). It is not for fetching data
or computing values; see "You Might Not Need an Effect".
- Docs: https://react.dev/learn/synchronizing-with-effects and https://react.dev/learn/you-might-not-need-an-effect
- Example: `client/src/routes/RouteErrorPage.tsx`

### The React Compiler
The compiler rewrites components at build time so they skip unnecessary re-renders automatically. That is
why this codebase does not use `useMemo`, `useCallback` or `React.memo`. ESLint's React hooks rules report
code the compiler cannot handle, as errors.
- Docs: https://react.dev/learn/react-compiler
- Example: `client/vite.config.ts`, `client/eslint.config.js`

### Tailwind CSS, theme variables and shadcn/ui
Styling uses Tailwind utility classes in `className` (`text-muted-foreground`, `px-4`). The colors behind
those names are CSS variables in `styles/index.css`, with a light set and a dark set. Dark mode switches
when `<html>` has the `dark` class. shadcn/ui components are source files copied into `components/ui`, so
they belong to this repo and can be edited. `asChild` lets a shadcn `Button` style a different element,
such as a router `<Link>`.
- Docs: https://tailwindcss.com/docs/styling-with-utility-classes, https://ui.shadcn.com/docs/theming,
  https://ui.shadcn.com/docs/components/radix/button
- Examples: `client/src/styles/index.css`, `client/src/app/color-scheme.ts`, `client/src/routes/NotFoundPage.tsx`

### Testing like a user: React Testing Library and MSW
Tests render the real routes in a *memory router* (the URL lives in memory, not the address bar) and find
elements the way a user would, by role and accessible name (`getByRole('heading', { name: 'Library' })`),
not by CSS class. MSW intercepts network calls in tests, like a fake `HttpMessageHandler`; any request
without a handler fails the test.
- Docs: https://testing-library.com/docs/queries/about#priority, https://mswjs.io/docs/
- Examples: `client/src/app/routes.test.tsx`, `client/src/test/render.tsx`, `client/src/test/setup.ts`

## Slice (c): sign-in, invitations and the app shell

### The generated API client (openapi-fetch)
The API publishes an OpenAPI document at build time; `openapi-typescript` turns it into TypeScript types,
like an NSwag-generated client but types only. `api.GET('/api/auth/me')` is checked against those types: a
wrong path or field is a compile error. Cross-cutting concerns (anti-forgery header, 401 handling) are
*middleware* on the client, like a `DelegatingHandler` on an `HttpClient`.
- Docs: https://openapi-ts.dev/openapi-fetch/
- Example: `client/src/api/client.ts`

### Custom hooks
A custom hook is a function whose name starts with `use` and that calls other hooks. It is how React shares
logic between components, the way you would extract a service class. Components call `useMe()` and never
know a query or a URL is involved.
- Docs: https://react.dev/learn/reusing-logic-with-custom-hooks
- Example: `client/src/features/auth/hooks/useMe.ts`

### `useQuery` and query keys
`useQuery({ queryKey, queryFn })` reads server data through the cache. The key is the cache entry's
identity (like a cache key in `IMemoryCache`): two components asking for `['auth', 'me']` share one request
and one result. The hook returns `isPending`, `isError` and `data`, which drive loading, error and content
states. Keys for a feature live in one file so they never drift apart.
- Docs: https://tanstack.com/query/latest/docs/framework/react/guides/query-keys
- Examples: `client/src/features/auth/hooks/auth-keys.ts`, `client/src/features/auth/hooks/useInvitation.ts`

### `useMutation` and invalidation
A mutation sends a change (POST, PUT, DELETE). After it succeeds, it tells the cache which keys are now out
of date, and any screen showing them refetches. Signing in is a special case: the response already says who
the user is, so `startSession` clears the old user's cache and writes the new `me` directly (commented in the
code).
- Docs: https://tanstack.com/query/latest/docs/framework/react/guides/mutations
- Example: `client/src/features/auth/hooks/useAuthMutations.ts`

### Forms: React Hook Form + Zod
A Zod schema declares the form's fields and rules once, like a FluentValidation validator, and also yields
the TypeScript type of the form values. React Hook Form keeps field values in the inputs themselves
(`register`), so typing does not re-render the whole form. `useFormState` subscribes a component to just the
errors it shows. Server validation errors (problem details `errors`) are mapped back onto the same fields.
- Docs: https://react-hook-form.com/get-started#SchemaValidation, https://zod.dev/
- Examples: `client/src/features/auth/schemas.ts`, `client/src/features/auth/components/LoginForm.tsx`,
  `client/src/components/shared/TextField.tsx`, `client/src/lib/form-errors.ts`

### Route guards: `RequireAuth` and `<Navigate>`
A layout route with no path of its own can wrap a group of routes, like an `[Authorize]` attribute on a
controller. `RequireAuth` reads `useMe()`: while loading it shows a spinner, when signed out it renders
`<Navigate to="/login?returnTo=…">` (a redirect expressed as markup), otherwise `<Outlet />`.
- Docs: https://reactrouter.com/api/components/Navigate
- Example: `client/src/features/auth/components/RequireAuth.tsx`, `client/src/app/routes.tsx`

### URL state: `useSearchParams`
Values that should survive a reload or a shared link live in the URL. `useSearchParams` reads the query
string, like `[FromQuery]`: `returnTo` on the login page, the invitation `token` on the accept-invite page.
- Docs: https://reactrouter.com/api/hooks/useSearchParams
- Examples: `client/src/routes/LoginPage.tsx`, `client/src/routes/AcceptInvitePage.tsx`

### `NavLink` and the app shell
`NavLink` is a `Link` that knows whether it points at the current page, so the sidebar can highlight it.
The shell (sidebar-07 block from shadcn) is an ordinary layout route around the signed-in pages.
- Docs: https://reactrouter.com/api/components/NavLink, https://ui.shadcn.com/blocks/sidebar
- Examples: `client/src/app/shell/AppSidebar.tsx`, `client/src/app/shell/NavUser.tsx`

### `useSyncExternalStore`
Subscribes a component to something outside React (here a CSS media query) without an effect and state. React
calls your `subscribe` and `getSnapshot` functions and re-renders when the value changes, like an
`IObservable` adapter.
- Docs: https://react.dev/reference/react/useSyncExternalStore
- Example: `client/src/hooks/use-mobile.ts`

### End-to-end tests (Playwright)
Playwright drives a real browser against the running app (the Docker image), like Selenium but with
auto-waiting assertions. The auth tests change data, so they run only against a throwaway stack.
- Docs: https://playwright.dev/docs/writing-tests
- Example: `client/e2e/auth.spec.ts`

## Slice (d): books (library page, detail, add and edit)

### Rendering lists and conditional content
JSX is an expression, so lists are `items.map(item => <li key={item.id}>…</li>)` and optional parts are
`{condition && <Thing />}` or a ternary. `key` tells React which item is which between renders, like a
primary key; use a stable id, never the array index, or React mixes up rows when one is removed.
- Docs: https://react.dev/learn/rendering-lists, https://react.dev/learn/conditional-rendering
- Example: `client/src/routes/LibraryPage.tsx`

### Path parameters: `useParams`
`/books/:copyId` puts the id in the URL path, like a `{copyId}` route template in ASP.NET Core;
`useParams()` reads it. TypeScript cannot see the route table, so every parameter is typed as possibly
undefined; `useRequiredParam` checks once and returns a plain string.
- Docs: https://reactrouter.com/api/hooks/useParams
- Examples: `client/src/lib/use-required-param.ts`, `client/src/routes/BookDetailPage.tsx`

### Pagination from the URL, and `placeholderData`
The library page reads `?page=` with `useSearchParams` and puts it in the query key, so each page is its
own cache entry and the Previous/Next buttons are plain links. `placeholderData: keepPreviousData` keeps
the old page on screen while the next one loads, instead of flashing a spinner.
- Docs: https://tanstack.com/query/latest/docs/framework/react/guides/paginated-queries
- Examples: `client/src/features/books/hooks/useCopies.ts`, `client/src/components/shared/Pager.tsx`

### `mutateAsync`, invalidation and removing a deleted item
`mutateAsync` returns a promise, so a form submit handler can `await` the save: the form stays in its
"Saving…" state, and a rejection (validation errors) comes back to the form. After a save, the hooks
*invalidate* `['copies']` and `['tags']` and TanStack Query refetches whatever is on screen; after a delete,
the copy's own detail entry is *removed* instead, since refetching it would only return 404.
- Docs: https://tanstack.com/query/latest/docs/framework/react/guides/invalidations-from-mutations
- Examples: `client/src/features/books/hooks/useCopyMutations.ts`, `client/src/routes/NewBookPage.tsx`

### Lists of fields: `useFieldArray`
A form value that is a list (the book's contributors) is managed with `useFieldArray`: it gives one entry
per row, each with a stable `id` for the React key, plus `append` and `remove`. Inputs register as
`authors.0.name`, `authors.1.name`, and so on.
- Docs: https://react-hook-form.com/docs/usefieldarray
- Example: `client/src/features/books/components/AuthorsField.tsx`

### Controlled components and `<Controller>`
A native `<input>` keeps its own value, and `register()` reads it from the DOM (an *uncontrolled* input).
The Radix checkbox is a button, and the tag editor is a custom widget, so React must hold their value and
pass it in: they are *controlled*. `<Controller>` is React Hook Form's adapter for them, handing over
`value` and `onChange`.
- Docs: https://react.dev/learn/sharing-state-between-components#controlled-and-uncontrolled-components,
  https://react-hook-form.com/docs/usecontroller/controller
- Examples: `client/src/components/shared/CheckboxField.tsx`, `client/src/features/books/components/TagsField.tsx`

### Reacting to a form value: `useWatch`
The signature-notes box appears only when "Signed" is ticked. `useWatch({ name: 'isSigned' })` re-renders the
component when that value changes, so the form's own value drives the UI; there is no separate state to keep
in step.
- Docs: https://react-hook-form.com/docs/usewatch
- Example: `client/src/features/books/components/BookForm.tsx`

### Optimistic concurrency in a form
The edit form keeps the `version` numbers it was loaded with as ordinary form values, just like a hidden
`RowVersion` field in an MVC form. The server answers 409 when they are stale, and the page offers to reload.
- Docs: https://react-hook-form.com/docs/useform#defaultValues
- Examples: `client/src/features/books/schemas.ts` (`fromCopy`), `client/src/routes/EditBookPage.tsx`

### Resetting a component with `key`
Changing a component's `key` makes React throw the old instance away and mount a new one with fresh state.
After a conflict, "Reload latest" refetches the book and bumps the form's key, so the form starts over from
the new data. It is the React way to say "re-initialize", instead of an effect that copies props into state.
- Docs: https://react.dev/learn/preserving-and-resetting-state#option-2-resetting-state-with-a-key
- Example: `client/src/routes/EditBookPage.tsx`

### Dialogs and toasts from Radix primitives
The delete confirmation is Radix's `AlertDialog` (through shadcn): it traps focus, starts on Cancel, closes
on Escape and returns focus to the button that opened it. Toasts are Radix's `Toast`, fed by a tiny store
outside React (`toast(...)` can be called from anywhere) that components read with `useSyncExternalStore`.
- Docs: https://www.radix-ui.com/primitives/docs/components/alert-dialog,
  https://www.radix-ui.com/primitives/docs/components/toast
- Examples: `client/src/components/shared/ConfirmDialog.tsx`, `client/src/lib/toast.ts`,
  `client/src/components/shared/Toaster.tsx`

## Slice (e): add a book by ISBN

### Writing to the URL: `setSearchParams`
Clicking "Look up" changes nothing but the URL (`/books/new?isbn=978…`). The page re-renders, reads the ISBN
back with `useSearchParams`, and the lookup query keyed by it runs. Reload, Back and a shared link all show
the same lookup for free. Think of the query string as the page's view model, and of the handler as a
redirect to a new state, not a method that changes fields.
- Docs: https://reactrouter.com/api/hooks/useSearchParams
- Example: `client/src/routes/NewBookPage.tsx`

### A query that waits: `enabled`, and a POST used as a query
`useQuery({ enabled: isbn !== null })` does nothing until there is an ISBN. The lookup endpoint is a POST,
because it saves a new result to the catalog, but asking twice gives the same answer, so it is cached and
refetched like any read. A mutation (`useMutation`) is for actions that should run once per click.
- Docs: https://tanstack.com/query/latest/docs/framework/react/guides/disabling-queries
- Example: `client/src/features/lookup/hooks/useIsbnLookup.ts`

### One pure function behind every ISBN check
`normalizeScan` is plain TypeScript, with no React, so it is unit-tested like a static C# helper. The lookup
box, the book form's ISBN field (through a Zod `superRefine`) and, in slice (h), the scanner all call it, so
they cannot disagree.
- Docs: https://zod.dev/api#superrefine
- Examples: `client/src/features/bulk-add/normalizeScan.ts`, `client/src/features/lookup/components/IsbnLookupForm.tsx`

### Branching on a query's state
A query is always in exactly one of these states: pending, error or success. TypeScript knows which, so after
`if (lookup.isPending) return …` and `if (lookup.isError) return …`, `lookup.data` is no longer `undefined`.
The page renders a different block for each answer (found, not found, unavailable), like a `switch` over a
discriminated union.
- Docs: https://tanstack.com/query/latest/docs/framework/react/guides/queries#query-basics
- Example: `client/src/routes/NewBookPage.tsx` (`result()`)

### Deriving values during render
The "Filled from Open Library." notes are computed from props each time the form renders (`filled(name)`).
Nothing is stored in state, and no effect keeps anything in step: if a value can be computed from props or
other state, compute it.
- Docs: https://react.dev/learn/you-might-not-need-an-effect#updating-state-based-on-props-or-state
- Example: `client/src/features/books/components/BookForm.tsx`

## Slice (f): covers

### Holding a DOM element: `useRef`
The photo button opens a hidden `<input type="file">` by calling `fileInput.current?.click()`. A ref is a box
that survives re-renders without causing one, like a field holding a reference to a WinForms control. React
fills it in when it renders the element. Use refs for talking to the DOM (focus, click, measure), not for
data the screen shows.
- Docs: https://react.dev/learn/manipulating-the-dom-with-refs
- Example: `client/src/features/books/components/CoverPhotoControls.tsx`

### State that resets itself
`BookCover` remembers *which* cover failed to load (`failedId`), not just "it failed". When the component is
given a new cover, `failedId !== coverId` and it simply tries again, so no effect is needed to reset a flag
when a prop changes.
- Docs: https://react.dev/learn/you-might-not-need-an-effect#adjusting-some-state-when-a-prop-changes
- Example: `client/src/features/books/components/BookCover.tsx`

### Uploading a file through the generated client
The upload is `multipart/form-data`: the hook builds a `FormData` in openapi-fetch's `bodySerializer`, and
the browser sets the content type and boundary itself. `mutate(file, { onSuccess, onError })` attaches
callbacks for one call only, here to show a toast; the hook's own `onSuccess` still invalidates the cache.
- Docs: https://openapi-ts.dev/openapi-fetch/api#bodyserializer,
  https://tanstack.com/query/latest/docs/framework/react/guides/mutations#mutation-side-effects
- Example: `client/src/features/books/hooks/useCoverMutations.ts`

## Slice (g): search, filters and sort

### The URL as the page's state, parsed with Zod
Search, filters, sort, page and grid/list all live in the query string. `readView` parses it with a Zod
schema, much like model binding with validation: each field has a type, and `.catch(undefined)` turns a
bad value (`?format=Scroll`) into "not set" instead of an error. `writeView` turns the view back into a
query string, leaving out defaults. There is no `useState` for any of it, so the screen and the URL cannot
disagree, and reload, bookmarks and Back work without extra code.
- Docs: https://reactrouter.com/api/hooks/useSearchParams, https://zod.dev/api#catch
- Example: `client/src/features/library/library-view.ts`

### A custom hook around the URL: `useLibraryView`
The hook returns the parsed `view` and an `update(changes)` function that navigates to a new URL. It passes
a *function* to `setSearchParams` (`current => next`), which reads the URL as it is when the update runs,
not as it was when the component rendered: the same reason you would re-read a value inside a lock rather
than trust a copy taken earlier.
- Docs: https://react.dev/learn/reusing-logic-with-custom-hooks
- Example: `client/src/features/library/hooks/useLibraryView.ts`

### A query key built from the request
`useCopyList(toListQuery(view))` puts the whole request (search, filters, sort, page) in the query key.
Each combination is cached on its own, like a dictionary keyed by the request; a filter change is just a
new key, so TanStack Query fetches it, and Back shows the previous key's cached results at once.
- Docs: https://tanstack.com/query/latest/docs/framework/react/guides/query-keys
- Example: `client/src/features/books/hooks/useCopies.ts`

### Debouncing input with a timer and a ref
The search box is a controlled input (its text is React state, so typing shows at once), but the URL only
changes after typing pauses for 300 ms. Each keystroke restarts a browser timer whose ID is kept in a ref,
since changing it should not re-render. The only effect is a cleanup that cancels a pending timer when the
page closes: effects are for synchronizing with things outside React, and a timer is one.
- Docs: https://react.dev/learn/referencing-values-with-refs, https://react.dev/learn/synchronizing-with-effects
- Example: `client/src/features/library/components/SearchBox.tsx`

### Adjusting state when a prop changes, during render
When Back changes the URL's search, the box must show it. Instead of an effect, `SearchBox` remembers the
last query it saw and, when the prop differs, sets its state *during render*. React then re-renders
straight away, before painting, so the stale text never shows.
- Docs: https://react.dev/learn/you-might-not-need-an-effect#adjusting-some-state-when-a-prop-changes
- Example: `client/src/features/library/components/SearchBox.tsx`

### A form that starts from the URL each time it opens
The filters panel is a Radix Sheet (a dialog). Its content is only mounted while it is open, so the
React Hook Form inside starts from the URL's filters every time, without any code to reset it. Applying
the form writes the filters into the URL and closes the panel; whether it is open is ephemeral `useState`.
- Docs: https://www.radix-ui.com/primitives/docs/components/dialog, https://react-hook-form.com/docs/useform
- Example: `client/src/features/library/components/FiltersSheet.tsx`

## Slice (h): bulk add

### Client state with `useReducer`
The scanning queue is state the server does not know about yet, so it lives in the page, in a reducer: a
pure function `(state, action) => newState`, like an event-sourced aggregate's `Apply`. Components
`dispatch({ type: 'isbn', isbn13, at })`; all the rules (a double trigger within a second is ignored, a
later rescan adds a copy, quantities stay 1 to 20) are in one place and tested without React. Time is
passed in with the action (`at`), so the reducer stays pure, much as you would inject a `TimeProvider`.
- Docs: https://react.dev/reference/react/useReducer, https://react.dev/learn/extracting-state-logic-into-a-reducer
- Examples: `client/src/features/bulk-add/session.ts`, `client/src/features/bulk-add/hooks/useBulkSession.ts`

### Persisting state to local storage
`useReducer`'s third argument reads local storage once, on the first render; an effect writes the
session back whenever it changes. Writing to storage is talking to something outside React, which is what
effects are for. Only the ISBNs, quantities and defaults are stored; lookup results are server data and
are fetched again.
- Docs: https://react.dev/reference/react/useReducer#avoiding-recreating-the-initial-state
- Example: `client/src/features/bulk-add/hooks/useBulkSession.ts`

### A query per row: `useQueries`
Each queued ISBN has its own lookup query, with the same key as the single-book lookup page, so the two
share the cache. `useQueries` takes a list that can grow and shrink and returns one result per entry. The
row's status ("Found", "Already owned", ...) is computed from the row and its query during render, never
stored. A small limiter in the query function keeps three requests in flight at most.
- Docs: https://tanstack.com/query/latest/docs/framework/react/reference/useQueries
- Examples: `client/src/features/bulk-add/hooks/useQueueLookups.ts`, `client/src/features/bulk-add/row-status.ts`

### Keeping focus with a ref
The scan input must have focus whenever a scan arrives. The page holds a ref to it and calls `focus()`
after each action, unless the user is typing in another field or a dialog is open. Dialogs return focus to
the input through Radix's `onCloseAutoFocus`. There are no global key listeners: a scanner is a keyboard,
so an ordinary input and a form submit handle it.
- Docs: https://react.dev/learn/manipulating-the-dom-with-refs
- Example: `client/src/routes/BulkAddPage.tsx` (`refocus`)

### An effect for a side effect: the scan tones
A tone plays when a new scan is accepted or its lookup finishes. The effect depends on two plain values,
the scan's sequence number and its status, so it runs only when one of them changes, never on an unrelated
re-render. The sound itself comes from the Web Audio API (oscillators, no audio files).
- Docs: https://react.dev/learn/synchronizing-with-effects, https://developer.mozilla.org/en-US/docs/Web/API/Web_Audio_API
- Examples: `client/src/routes/BulkAddPage.tsx`, `client/src/features/bulk-add/tones.ts`

### A store outside React: `useSyncExternalStore` for the mute switch
The mute switch lives in local storage. `useSyncExternalStore(subscribe, getSnapshot)` lets components read
it and re-render when it changes, like binding to an `INotifyPropertyChanged` source.
- Docs: https://react.dev/reference/react/useSyncExternalStore
- Example: `client/src/features/bulk-add/hooks/useMuted.ts`

### Watching a form without re-rendering: `form.subscribe`
The session defaults have no Apply button: every change goes into the session. `form.subscribe` calls back
on each change; subscribing is done in an effect whose cleanup unsubscribes.
- Docs: https://react-hook-form.com/docs/useform/subscribe
- Example: `client/src/features/bulk-add/components/SessionDefaultsPanel.tsx`

### Controlled components you can reuse: `TagsInput`
The tag editor was split into `TagsInput` (takes `value` and `onChange`, knows nothing about forms) and the
book form's `TagsField` (a `<Controller>` around it). The session defaults use the same `TagsInput`.
- Docs: https://react.dev/learn/sharing-state-between-components#controlled-and-uncontrolled-components
- Example: `client/src/features/books/components/TagsField.tsx`

## Slice (i): export

### A download is a link, not a fetch
The export is a file the browser should save, with its own progress bar and "Save as". So the page renders
an ordinary `<a href="/api/export?..." download>` and lets the browser make the request; the server marks
the response as an attachment and names the file. This is the one API URL the app builds itself: the
helper is typed from the generated `operations['ExportCopies']` type, so renaming a parameter on the
server breaks the build rather than the download.
- Docs: https://developer.mozilla.org/en-US/docs/Web/HTML/Element/a#download
- Examples: `client/src/features/export/export-url.ts`, `client/src/features/export/components/ExportForm.tsx`

### Carrying view state to another page in its URL
The library page's **Export** link is `<Link to={{ pathname: '/export', search }}>`, with the search,
filters and sort from the library's URL. The export page reads them with the same `readView`, so both pages
agree on what "the current results" are, and reload or a bookmark keeps them. Like passing a query object to
another controller action through the query string, rather than keeping it in a session.
- Docs: https://reactrouter.com/api/components/Link#to
- Examples: `client/src/routes/LibraryPage.tsx`, `client/src/routes/ExportPage.tsx`

### A radio group as a form field
shadcn's `RadioGroup` (Radix) is a controlled component: it takes `value` and reports changes through
`onValueChange`, not `onChange`, so React Hook Form's `<Controller>` connects the two. Each item gets a
`<label htmlFor>`, and the group sits in a `<fieldset>` with a `<legend>`, so screen readers announce
"File format, JSON, radio button, 1 of 2". The download link's address is derived during render from the
values `useWatch` returns.
- Docs: https://ui.shadcn.com/docs/components/radix/radio-group, https://react-hook-form.com/docs/usecontroller/controller
- Example: `client/src/features/export/components/ExportForm.tsx`

### Reusing a query for a number
The export page shows how many books each choice would export by asking the list endpoint for one item per
page and reading `total`. It is the same `useCopyList` hook as the library page, just with a different
request, so it gets its own cache entry and the same loading and error handling.
- Docs: https://tanstack.com/query/latest/docs/framework/react/guides/query-keys
- Example: `client/src/routes/ExportPage.tsx`

## Slice (j): admin screens

### A guard for a group of routes: `RequireAdmin`
The two admin pages sit under one parent route, `path: 'admin'`, whose element is `RequireAdmin`. Like an
`[Authorize(Roles = "Admin")]` attribute on a controller, it applies to every child: it renders `<Outlet />`
for admins and an "Admins only" message for everyone else. It reads the role from the same `useMe` query
`RequireAuth` already loaded, so no extra request is made. The sidebar hides the admin links with the same
check. This is only courtesy: the API refuses admin endpoints to members with 403 whatever the UI shows.
- Docs: https://reactrouter.com/start/data/routing#layout-routes
- Examples: `client/src/features/admin/components/RequireAdmin.tsx`, `client/src/app/routes.tsx`, `client/src/app/shell/AppSidebar.tsx`

### A mutation per row
Each user row renders its own `UserActions` component, which calls `useDisableUser()` itself. Every row
therefore has its own mutation state, so "pending" or "failed" belongs to that row and not the whole
table. The success and error messages are passed to `mutate(id, { onSuccess, onError })` for that one
call, because they mention the row's email. Afterwards the users list is invalidated and refetched, as
for any other change.
- Docs: https://tanstack.com/query/latest/docs/framework/react/guides/mutations#mutation-side-effects
- Examples: `client/src/features/admin/components/UserTable.tsx`, `client/src/features/admin/hooks/useUsers.ts`

### A mutation's answer kept as UI state: the invite link
Creating an invitation returns its link, and the server never sends it again. It is not something to cache
and refetch, so the page keeps it in `useState` after `onSuccess` and shows it until the admin leaves.
`key={invitation.id}` on the link panel gives each new invitation a fresh panel, so "Copied" from the last
one does not carry over. The clipboard API needs HTTPS or localhost (`window.isSecureContext`); otherwise
the button selects the text for the user to copy.
- Docs: https://react.dev/learn/preserving-and-resetting-state#option-2-resetting-state-with-a-key, https://developer.mozilla.org/en-US/docs/Web/API/Clipboard/writeText
- Examples: `client/src/routes/AdminInvitationsPage.tsx`, `client/src/features/admin/components/InviteLink.tsx`

## Cover lookup in the background (docs/SPEC.md 10.3)

### Polling with `refetchInterval`
A new book's cover arrives a few seconds after the book does, so a query that shows it asks again while the
cover is pending. `refetchInterval` accepts a function that receives the query and returns a number of
milliseconds or `false`; TanStack Query calls it after every answer, so the decision comes from the data just
received and polling stops by itself when the status leaves `Pending`. It is the React-side equivalent of a
timer in a `BackgroundService`, without writing the timer, and no `useEffect` is involved. The 30-second cap
counts answers (`query.state.dataUpdateCount`); `restartCoverPolling` resets that counter for "Refresh
cover" and "Find missing covers".
- Docs: https://tanstack.com/query/latest/docs/framework/react/guides/important-defaults,
  https://tanstack.com/query/latest/docs/framework/react/reference/useQuery (`refetchInterval`)
- Examples: `client/src/features/books/cover-polling.ts`, `client/src/features/books/hooks/useCopies.ts`,
  `client/src/features/lookup/hooks/useIsbnLookup.ts`

### One query's cache entry shared by two screens
The single-book lookup and the bulk-add queue use the same query key, so both polling rules live in the same
cached query: whichever screen is mounted decides. Query functions in `useQueries` get their option types
from the call, so the shared `refetchInterval` callback is given an explicit `Query<IsbnLookupResult>`
parameter type.
- Docs: https://tanstack.com/query/latest/docs/framework/react/reference/useQueries
- Examples: `client/src/features/bulk-add/hooks/useQueueLookups.ts`, `client/src/features/lookup/hooks/useIsbnLookup.ts`

### A component made from data, not images: `CoverPlaceholder`
The placeholder is drawn on every render from the title (a hash picks one of five theme colors), so nothing is
stored or downloaded. Its text sizes use container query units (`cqw`, a percentage of the surrounding
box's width), so one component works as a 48px thumbnail and a 160px detail cover. The colors are CSS
variables from the theme (`color-mix` of `--chart-N` into `--muted`), so dark mode and later restyling apply.
- Docs: https://tailwindcss.com/docs/responsive-design#container-queries,
  https://developer.mozilla.org/en-US/docs/Web/CSS/color_value/color-mix
- Example: `client/src/components/shared/CoverPlaceholder.tsx`

### A dropdown menu with an action: `LibraryMenu`
shadcn's `DropdownMenu` (Radix) is a menu button with keyboard support built in. An item's `onSelect` runs the
mutation; the result (how many covers were queued) goes to a toast from the mutation's own `onSuccess`.
- Docs: https://ui.shadcn.com/docs/components/dropdown-menu
- Example: `client/src/features/library/components/LibraryMenu.tsx`

## The Summary page
### One query, several cards that each own their states
The page makes one request (`useSummary`, key `['summary']`) and passes the result to five cards. Each card
(`SummaryCard`) turns the query's `status` into its own skeleton, error-with-retry or empty message, so a card
never has to wait for or hide the others. Think of it as one repository call feeding five view components. The
query is invalidated by every copy and edition mutation (`useInvalidateBooks`), so the page is current when you
return to it; nothing is copied into state.
- Docs: https://tanstack.com/query/latest/docs/framework/react/guides/query-invalidation
- Examples: `client/src/routes/SummaryPage.tsx`, `client/src/features/summary/components/SummaryCard.tsx`

### A chart that is also a list of links: `EraCard`
shadcn's `chart` is a thin wrapper over Recharts: `ChartContainer` supplies the size and the theme colours
(`--color-copies` comes from the `ChartConfig`), and you compose Recharts' own `<BarChart>`, `<Bar>` and
`<XAxis>`. The SVG is hidden from assistive technology (`aria-hidden`) because the same numbers are repeated
under it as a list of real links, which is what keyboard and screen-reader users get. Clicking a bar uses
`useNavigate` inside an event handler, the right place for navigation that follows a user action.
- Docs: https://ui.shadcn.com/docs/components/chart, https://recharts.org/en-US/api/BarChart
- Examples: `client/src/features/summary/components/EraCard.tsx`, `client/src/features/summary/components/ShareBars.tsx`

### A popup with ephemeral state: `ZoomableCover`
The open/closed flag of the cover popup is plain `useState`, like a private bool field on a view-model: it is not server data and not worth putting in the URL. The popup is the shadcn `Dialog` (Radix), which handles focus trapping, Escape and an accessible title for you; the picture is wrapped in a real `<button>` so keyboard users can open and close it. Docs: [useState](https://react.dev/reference/react/useState). Demonstrated in `client/src/features/books/components/ZoomableCover.tsx`.

### Hiding what a role cannot do: `useCanEdit` and `RequireEditor`
`useCanEdit` is a custom hook that derives "may this user change data?" from the `useMe` query on each render, like a computed property: nothing is copied into state, so there is nothing to keep in sync. Components call it and simply skip the buttons. `RequireEditor` is a layout route (an `<Outlet />` wrapper, like middleware for a group of pages) that redirects Viewers with `<Navigate>`. The toast it shows is a side effect on something outside React, so it lives in a `useEffect`. All of this is a courtesy; the API's 403 is the real protection. Docs: [Navigate](https://reactrouter.com/api/components/Navigate), [Outlet](https://reactrouter.com/api/components/Outlet). Demonstrated in `client/src/features/auth/hooks/useCanEdit.ts` and `client/src/features/auth/components/RequireEditor.tsx`.

### A toast with an action, and work that outlives the page: Undo
The "Book deleted" toast carries an `action` (a label and a callback) and a longer `duration`, so the toast store in `lib/toast.ts` stays a plain list of messages and the `Toaster` renders Radix's `ToastAction` for it. The page that raised the toast is gone by the time someone clicks Undo (the delete navigates to the library), so the click handler uses `mutateAsync`, which returns a promise that settles whether or not the component is still mounted; `mutate(..., { onSuccess })` callbacks are dropped when the component unmounts, like an event handler on a disposed control. The restore mutation itself invalidates the affected query keys from its own options, which are kept. Docs: [useMutation](https://tanstack.com/query/latest/docs/framework/react/reference/useMutation). Demonstrated in `client/src/routes/BookDetailPage.tsx`, `client/src/features/trash/hooks/useTrash.ts` and `client/src/components/shared/Toaster.tsx`.

### URL state with several independent pieces: `useAttentionView`
The Needs attention page keeps a lot of view state (filters, sort, which checks are shown, which cards are open, each card's page) and all of it is in the URL, like a set of query-string parameters bound to a view model. `readAttentionView` and `writeAttentionView` are plain functions that convert between `URLSearchParams` and a typed object, so they can be unit-tested without React; the hook only wires them to React Router's `useSearchParams`. Reusing the library's `readView`/`writeView` for the filter part is what lets the same filter controls work on both pages. Docs: [useSearchParams](https://reactrouter.com/api/hooks/useSearchParams). Demonstrated in `client/src/features/attention/attention-view.ts` and `client/src/features/attention/hooks/useAttentionView.ts`.

### Fetching only when something is opened: the `enabled` option
Each card's rows are a separate query with `enabled: open`, so a closed card makes no request, like lazy-loading a navigation property only when it is first accessed. When the card opens, the query key is the same as any other, so the result is cached and refreshed by the shared `['attention']` invalidation. `keepPreviousData` keeps the old rows on screen while the next page loads. Docs: [Disabling queries](https://tanstack.com/query/latest/docs/framework/react/guides/disabling-queries). Demonstrated in `client/src/features/attention/hooks/useAttention.ts` and `client/src/features/attention/components/AttentionCard.tsx`.

### Row-level mutations and array query parameters: duplicate groups
Each copy card in a duplicate group calls `useDeleteCopy(copy.copyId)` itself, so every row has its own mutation state (its Delete button disables while *its* request runs), the way each row of a grid could own a command object. Hooks cannot be called in a loop, which is why the row is a small component rather than a `map` callback that calls the hook. "Both are real" sends the group's IDs as a JSON body; its Undo sends them as a repeated query parameter (`?copyIds=a&copyIds=b`), which `openapi-fetch` writes from a plain `string[]`. Both mutations invalidate `['attention']` and `['copies']` from their own options, so the list and the library page refresh without hand-written cache updates. Docs: [useMutation](https://tanstack.com/query/latest/docs/framework/react/reference/useMutation), [Rules of Hooks](https://react.dev/reference/rules/rules-of-hooks). Demonstrated in `client/src/features/attention/components/AttentionRows.tsx` and `client/src/features/attention/hooks/useAttention.ts`.

### An expandable section: `aria-expanded`
A card's header is a `<button>` inside the `<h2>` with `aria-expanded` and `aria-controls`, the standard accessible pattern for an accordion; no component library is needed for something this small. The open state is not `useState` but the URL, so a reload keeps the card open. Docs: [Accordion pattern](https://www.w3.org/WAI/ARIA/apg/patterns/accordion/). Demonstrated in `client/src/features/attention/components/AttentionCard.tsx`.

### An inline edit form that exists only while editing: `LibraryRow`
Instead of one always-present form, each library row swaps its name for a `<RenameLibraryForm>` while a
`useState` flag says it is open, and the form is unmounted on Save or Cancel. Because React Hook Form reads
`defaultValues` only when the form mounts, every time the form opens it starts from the library's *current*
name, with no `useEffect` to reset it (think of a modal dialog that is constructed fresh each time it is
shown). The flag is ephemeral UI state, so it stays out of the URL; the name itself comes from the query and
the mutation invalidates the library and user lists. Docs:
[Preserving and resetting state](https://react.dev/learn/preserving-and-resetting-state). Demonstrated in
`client/src/features/admin/components/LibrarySection.tsx`.

### Overriding a default for one query: `staleTime: 0`
The app's `QueryClient` treats data as fresh for 30 seconds, so reopening a page inside that window shows the
cached result without asking the server (think of it as an output cache with a 30 second duration). The
activity log is written by almost every action in the app and read only on its own page, so rather than add an
invalidation to every mutation, `useActivityList` sets `staleTime: 0` for itself: the cached rows still show
instantly, then the query refetches each time the page mounts. The per-query option wins over the client's
default. Docs: [Important defaults](https://tanstack.com/query/latest/docs/framework/react/guides/important-defaults).
Demonstrated in `client/src/features/activity/hooks/useActivity.ts`.

### Filters as plain labelled controls driven by the URL: `ActivityFilters`
Each filter is a native `<select>` or `<input type="date">` with a `<label htmlFor>`: no custom widget, so
keyboard and screen-reader behaviour comes free. They are *controlled* by the URL (`value` comes from the parsed
view, `onChange` navigates), so there is no `useState` and a shared link reproduces the filtered list. The pure
`readActivityView` and `writeActivityView` functions do the parsing, like a model binder, and are unit tested
without rendering. Docs: [Choosing the state structure](https://react.dev/learn/choosing-the-state-structure).
Demonstrated in `client/src/features/activity/components/ActivityFilters.tsx` and
`client/src/features/activity/activity-view.ts`.
