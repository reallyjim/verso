import { useSearchParams } from 'react-router'
import { readActivityView, writeActivityView, type ActivityView } from '@/features/activity/activity-view'

/**
 * The activity page's view state, read from and written to the URL (CLAUDE.md rule 3), like
 * `useAttentionView`. There is no useState: `update` navigates, and the query key follows the URL.
 */
export function useActivityView() {
  const [searchParams, setSearchParams] = useSearchParams()
  const view = readActivityView(searchParams)

  return {
    view,
    /** Changes filters; the page goes back to 1 unless the change is the page itself. */
    update: (changes: Partial<ActivityView>) => {
      setSearchParams(writeActivityView({ ...view, page: 1, ...changes }), { flushSync: true })
    },
    clear: () => {
      setSearchParams(new URLSearchParams())
    },
  }
}
