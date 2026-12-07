import { QueryClientProvider } from '@tanstack/react-query'
import { createBrowserRouter } from 'react-router'
// The DOM build of RouterProvider: it can render a navigation synchronously when asked (flushSync).
import { RouterProvider } from 'react-router/dom'
import { createQueryClient } from '@/app/query-client'
import { createRoutes } from '@/app/routes'
import { connectSessionExpiry } from '@/app/session'
import { Toaster } from '@/components/shared/Toaster'
import { TooltipProvider } from '@/components/ui/tooltip'

// Created once, at module load, not inside the component: re-creating them on every render would
// throw away the cache and the router state.
const queryClient = createQueryClient()
const router = createBrowserRouter(createRoutes())
connectSessionExpiry(queryClient)

/**
 * The root component. "Providers" make shared services available to every component below them,
 * much like registering singletons in ASP.NET Core's DI container.
 */
export function App() {
  return (
    <QueryClientProvider client={queryClient}>
      <TooltipProvider>
        <RouterProvider router={router} />
        <Toaster />
      </TooltipProvider>
    </QueryClientProvider>
  )
}
