import { useEffect } from 'react'
import { isRouteErrorResponse, useRouteError } from 'react-router'
import { Button } from '@/components/ui/button'

/**
 * The top-level error boundary (docs/SPEC.md 16). React Router renders this instead of the page when a
 * route throws. The user sees a friendly message; the details go to the browser console only.
 */
export function RouteErrorPage() {
  const error = useRouteError()

  // Logging writes to something outside React (the console), so it belongs in an effect rather than in
  // the render itself, which React may run more than once.
  useEffect(() => {
    console.error(error)
  }, [error])

  const detail = isRouteErrorResponse(error) ? `${error.status} ${error.statusText}` : null

  return (
    <main className="mx-auto max-w-xl space-y-4 px-4 py-16">
      <h1 className="font-heading text-2xl font-semibold">Something went wrong</h1>
      <p className="text-muted-foreground">
        Verso hit an unexpected problem. Reloading the page usually helps.
        {detail && <span className="mt-2 block text-sm">({detail})</span>}
      </p>
      <Button onClick={() => window.location.reload()}>Reload</Button>
    </main>
  )
}
