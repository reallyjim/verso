import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import { attentionKeys } from '@/features/attention/hooks/attention-keys'
import { toCheckQuery, toCountsQuery, type CheckKey } from '@/features/attention/attention-view'
import type { LibraryView } from '@/features/library/library-view'

/** The count of every check under the current filters, in one request (GET /api/attention). */
export function useAttentionCounts(filters: LibraryView) {
  const query = toCountsQuery(filters)
  return useQuery({
    queryKey: attentionKeys.counts(query),
    queryFn: () => unwrap(api.GET('/api/attention', { params: { query } })),
    placeholderData: keepPreviousData,
  })
}

/**
 * One check's rows (GET /api/attention/{check}). `enabled` keeps a card that is closed from asking at all:
 * the rows are only fetched once the card is opened.
 */
export function useAttentionCheck(check: CheckKey, filters: LibraryView, page: number, enabled: boolean) {
  const query = toCheckQuery(filters, page)
  return useQuery({
    queryKey: attentionKeys.check(check, query),
    queryFn: () => unwrap(api.GET('/api/attention/{check}', { params: { path: { check }, query } })),
    enabled,
    placeholderData: keepPreviousData,
  })
}
