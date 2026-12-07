import { useSearchParams } from 'react-router'
import { readView, writeView, type LibraryView } from '@/features/library/library-view'

/**
 * The library page's view state, read from and written to the URL (docs/SPEC.md 9; CLAUDE.md rule 3).
 *
 * A custom hook is just a function whose name starts with "use" and that calls other hooks; it lets several
 * components share this logic without sharing a parent's state. There is no useState here: the URL *is* the
 * state. `update` navigates to a new URL, React Router re-renders the page, `readView` reads the new values,
 * and the list query's key changes with them, so TanStack Query fetches (or serves from cache) the new results.
 */
export function useLibraryView() {
  const [searchParams, setSearchParams] = useSearchParams()
  const view = readView(searchParams)

  /**
   * Changes part of the view. Any change other than the page itself goes back to page 1, since page 5 of
   * the old results means nothing for the new ones. `replace` swaps the current history entry instead of
   * adding one, so refining a search while typing does not fill the back button with every pause.
   */
  function update(changes: Partial<LibraryView>, options: { replace?: boolean } = {}) {
    // React Router normally renders a navigation as a transition: in the background, while the old screen
    // (and its event handlers, holding the old `view`) stays usable. A second quick change, such as removing
    // a filter and then picking a sort, could then be built on the old URL and bring the filter back.
    // flushSync renders the new URL before this handler returns, so the next event sees it.
    setSearchParams(writeView({ ...view, page: undefined, ...changes }), {
      replace: options.replace,
      flushSync: true,
    })
  }

  return { view, update }
}
