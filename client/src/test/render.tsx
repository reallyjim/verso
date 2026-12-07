import { QueryClientProvider } from '@tanstack/react-query'
import { render } from '@testing-library/react'
import { createMemoryRouter } from 'react-router'
import { RouterProvider } from 'react-router/dom'
import { createQueryClient } from '@/app/query-client'
import { createRoutes } from '@/app/routes'
import { connectSessionExpiry } from '@/app/session'
import { Toaster } from '@/components/shared/Toaster'
import { TooltipProvider } from '@/components/ui/tooltip'

/**
 * Renders the real route table at a given URL, with a fresh query cache, wired exactly like App.tsx.
 * A memory router keeps the URL in memory instead of the browser's address bar; `router.state.location`
 * tells a test where the app navigated to.
 */
export function renderRoute(path: string) {
  const router = createMemoryRouter(createRoutes(), { initialEntries: [path] })
  const queryClient = createQueryClient()
  queryClient.setDefaultOptions({ queries: { retry: false } })
  connectSessionExpiry(queryClient)

  const result = render(
    <QueryClientProvider client={queryClient}>
      <TooltipProvider>
        <RouterProvider router={router} />
        <Toaster />
      </TooltipProvider>
    </QueryClientProvider>,
  )
  return { ...result, router, queryClient }
}
