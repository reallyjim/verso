import { Outlet } from 'react-router'

/**
 * The layout every page renders inside. <Outlet /> is where the matched child route appears.
 * The real app shell (navigation, user menu) replaces this placeholder in a later slice.
 */
export function RootLayout() {
  return (
    <div className="min-h-svh bg-background text-foreground">
      <header className="border-b border-border">
        <div className="mx-auto max-w-5xl px-4 py-3">
          <span className="font-heading text-lg font-semibold">Verso</span>
        </div>
      </header>
      <main className="mx-auto max-w-5xl px-4 py-8">
        <Outlet />
      </main>
    </div>
  )
}
