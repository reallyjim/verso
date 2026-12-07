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
- Examples: `client/src/app/routes.tsx`, `client/src/routes/RootLayout.tsx`, `client/src/routes/NotFoundPage.tsx`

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
