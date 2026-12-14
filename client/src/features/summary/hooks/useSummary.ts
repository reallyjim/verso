import { useQuery } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import type { components } from '@/api/generated/schema'
import { summaryKeys } from '@/features/books/hooks/book-keys'

export type Summary = components['schemas']['SummaryDto']
export type SummaryEdition = components['schemas']['SummaryEdition']
export type SummaryEra = components['schemas']['SummaryEra']

/**
 * Everything the Summary page shows, from one request (docs/SPEC.md 12.6), so the five cards appear together
 * and always agree with each other. The key is ['summary']: any mutation that changes copies or editions
 * invalidates it (useInvalidateBooks), so the page is current when you come back to it.
 */
export function useSummary() {
  return useQuery({
    queryKey: summaryKeys.all,
    queryFn: () => unwrap(api.GET('/api/summary')),
  })
}
