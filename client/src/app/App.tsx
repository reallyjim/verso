import { QueryClientProvider } from '@tanstack/react-query'
import { createBrowserRouter, RouterProvider } from 'react-router'
import { createQueryClient } from '@/app/query-client'
import { routes } from '@/app/routes'

// Created once, at module load, not inside the component: re-creating them on every render would
// throw away the cache and the router state.
const queryClient = createQueryClient()
const router = createBrowserRouter(routes)

/**
 * The root component. "Providers" make shared services available to every component below them,
 * much like registering singletons in ASP.NET Core's DI container.
 */
export function App() {
  return (
    <QueryClientProvider client={queryClient}>
      <RouterProvider router={router} />
    </QueryClientProvider>
  )
}
