import { useSearchParams } from 'react-router'
import {
  checkKeys,
  readAttentionView,
  writeAttentionView,
  type AttentionView,
  type CheckKey,
} from '@/features/attention/attention-view'
import type { LibraryView } from '@/features/library/library-view'

/**
 * The Needs attention page's view state, read from and written to the URL, like `useLibraryView` for the
 * library (docs/SPEC.md 12.7; CLAUDE.md rule 3). There is no useState: `update` navigates, React Router
 * re-renders, and the queries' keys change with the URL.
 */
export function useAttentionView() {
  const [searchParams, setSearchParams] = useSearchParams()
  const view = readAttentionView(searchParams)

  function write(next: AttentionView, options: { replace?: boolean } = {}) {
    // flushSync renders the new URL before the handler returns, so a second quick change builds on it
    // (the same reason as in useLibraryView).
    setSearchParams(writeAttentionView(next), { replace: options.replace, flushSync: true })
  }

  return {
    view,
    /** Changes the search, filters or sort. Every card goes back to its first page. */
    updateFilters: (changes: Partial<LibraryView>, options: { replace?: boolean } = {}) => {
      write({ ...view, filters: { ...view.filters, ...changes }, pages: {} }, options)
    },
    /** Shows or hides one check. At least one stays shown. */
    toggleCheck: (key: CheckKey) => {
      const checks = view.checks.includes(key) ? view.checks.filter((k) => k !== key) : [...view.checks, key]
      if (checks.length === 0) return
      write({ ...view, checks })
    },
    setOpen: (key: CheckKey, open: boolean) => {
      const opened = open ? [...view.open.filter((k) => k !== key), key] : view.open.filter((k) => k !== key)
      write({ ...view, open: opened, pages: { ...view.pages, [key]: undefined } })
    },
    setPage: (key: CheckKey, page: number) => {
      write({ ...view, pages: { ...view.pages, [key]: page } })
    },
    /** Clears the search, filters and check toggles; keeps the sort and the open cards. */
    clearFilters: () => {
      write({
        ...view,
        filters: { sort: view.filters.sort, dir: view.filters.dir },
        checks: [...checkKeys],
        pages: {},
      })
    },
  }
}
