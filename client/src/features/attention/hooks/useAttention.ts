import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import { attentionKeys } from '@/features/attention/hooks/attention-keys'
import { copyKeys } from '@/features/books/hooks/book-keys'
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

/**
 * "Both are real" (POST /api/attention/duplicate-dismissals): records that these copies were reviewed. The
 * group leaves the Needs attention list, so ['attention'] is invalidated, and ['copies'] too as the spec asks
 * for the library list to stay correct (docs/SPEC.md 12.7).
 */
export function useDismissDuplicates() {
  const invalidate = useInvalidateAfterDecision()
  return useMutation({
    mutationFn: (copyIds: string[]) =>
      unwrap(api.POST('/api/attention/duplicate-dismissals', { body: { copyIds } })),
    onSuccess: invalidate,
  })
}

/** The toast's Undo (DELETE /api/attention/duplicate-dismissals?copyIds=...): the group comes back. */
export function useUndoDuplicateDismissal() {
  const invalidate = useInvalidateAfterDecision()
  return useMutation({
    mutationFn: (copyIds: string[]) =>
      unwrap(api.DELETE('/api/attention/duplicate-dismissals', { params: { query: { copyIds } } })),
    onSuccess: invalidate,
  })
}

function useInvalidateAfterDecision() {
  const queryClient = useQueryClient()
  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: attentionKeys.all }),
      queryClient.invalidateQueries({ queryKey: copyKeys.all }),
    ])
}
