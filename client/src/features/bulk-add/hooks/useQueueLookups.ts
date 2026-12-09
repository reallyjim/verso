import { useQueries, type Query } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import { coverPollInterval } from '@/features/books/cover-polling'
import { createLimiter } from '@/features/bulk-add/limit-concurrency'
import { lookupKeys } from '@/features/lookup/hooks/lookup-keys'
import { isCoverPending, type IsbnLookupResult } from '@/features/lookup/hooks/useIsbnLookup'

/** At most three lookups at a time (docs/SPEC.md 8.5.3), shared by every row. */
const lookupSlot = createLimiter(3)

/**
 * One lookup query per ISBN in the queue, with the same key as the single-book lookup (useIsbnLookup), so
 * a book looked up on either page is not looked up again. There is no bulk lookup endpoint: each row asks
 * POST /api/lookup/isbn, which answers from the catalog when it already has the book.
 *
 * `useQueries` is useQuery for a list whose length changes: it returns one result per entry, in order.
 * Results are server data, so they stay in TanStack Query's cache; the queue only holds the ISBNs.
 */
export function useQueueLookups(isbns: string[]) {
  const results = useQueries({
    queries: isbns.map((isbn) => ({
      queryKey: lookupKeys.isbn(isbn),
      queryFn: () => lookupSlot(() => unwrap(api.POST('/api/lookup/isbn', { body: { isbn } }))),
      retry: false,
      // A scanning session can last an hour; don't re-ask for every row each time the window regains focus.
      staleTime: 10 * 60_000,
      // A row shows the placeholder until the background cover lookup is done, then the cover (cover-polling.ts).
      refetchInterval: (query: Query<IsbnLookupResult>) =>
        coverPollInterval(isCoverPending(query.state.data), query.state.dataUpdateCount),
    })),
  })
  return new Map(isbns.map((isbn, i) => [isbn, results[i]]))
}
