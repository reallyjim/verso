import { useQuery } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import type { components } from '@/api/generated/schema'
import { coverPollInterval } from '@/features/books/cover-polling'
import { lookupKeys } from '@/features/lookup/hooks/lookup-keys'

export type IsbnLookupResult = components['schemas']['IsbnLookupResult']
export type Edition = components['schemas']['EditionDto']

/** Whether the lookup found an edition whose cover is still being looked up. Shared with the bulk-add queue. */
export function isCoverPending(result: IsbnLookupResult | undefined): boolean {
  return result?.edition?.coverStatus === 'Pending'
}

/**
 * Looks up an ISBN (docs/SPEC.md 8.1). The ISBN comes from the URL (?isbn=…), so a reload or the back
 * button shows the same result.
 *
 * This is a query even though the endpoint is a POST: asking twice gives the same answer (the server saves
 * a new result to the catalog the first time and reads it from there afterwards), so it is safe to cache
 * and refetch like any read. `enabled: false` until there is an ISBN keeps it from running on the empty
 * page. No retry here: the server already retried the provider, and "not found" or "unavailable" come back
 * as ordinary answers, not errors.
 */
export function useIsbnLookup(isbn13: string | null) {
  return useQuery({
    queryKey: lookupKeys.isbn(isbn13 ?? ''),
    queryFn: () => unwrap(api.POST('/api/lookup/isbn', { body: { isbn: isbn13 ?? '' } })),
    enabled: isbn13 !== null,
    retry: false,
    // The preview shows the placeholder until the background cover lookup finishes (cover-polling.ts).
    refetchInterval: (q) => coverPollInterval(isCoverPending(q.state.data), q.state.dataUpdateCount),
  })
}
