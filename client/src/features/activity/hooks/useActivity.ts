import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import { toActivityQuery, type ActivityView } from '@/features/activity/activity-view'

/** The query key convention of docs/SPEC.md 12.3: `['activity', filters]`, derived from the URL's view. */
export const activityKeys = {
  all: ['activity'] as const,
  list: (view: ActivityView) => ['activity', view] as const,
}

/**
 * One page of the activity log, newest first (GET /api/admin/activity).
 *
 * `staleTime: 0` overrides the app's 30 second default. Almost every change anywhere writes an entry, and
 * only this page reads them, so rather than invalidate this key from every mutation in the app, the log is
 * simply read again each time the page opens.
 */
export function useActivityList(view: ActivityView) {
  return useQuery({
    queryKey: activityKeys.list(view),
    queryFn: () => unwrap(api.GET('/api/admin/activity', { params: { query: toActivityQuery(view) } })),
    placeholderData: keepPreviousData,
    staleTime: 0,
  })
}
