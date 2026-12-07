import { QueryClient } from '@tanstack/react-query'

/**
 * The QueryClient is TanStack Query's cache of server data, the only place server data lives in this app.
 * A factory (rather than a module-level singleton) lets each test start with an empty cache.
 */
export function createQueryClient(): QueryClient {
  return new QueryClient({
    defaultOptions: {
      queries: {
        // Data counts as fresh for 30 s, so moving between pages doesn't refetch everything immediately.
        staleTime: 30_000,
        // One retry smooths over a blip without making real errors slow to appear.
        retry: 1,
      },
    },
  })
}
