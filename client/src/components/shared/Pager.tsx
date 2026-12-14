import { ChevronLeftIcon, ChevronRightIcon } from 'lucide-react'
import { Link, useSearchParams } from 'react-router'
import { Button } from '@/components/ui/button'

/**
 * A new page of results starts at the top. The URL change re-renders the list in place, so the browser would
 * otherwise keep the old scroll position, down by the pager. This is an event handler (not an effect): the
 * scroll is the direct result of the click. The back button still restores its own position.
 */
const scrollToTop = () => {
  window.scrollTo({ top: 0, left: 0, behavior: 'instant' })
}

/**
 * Previous/next page links. The page lives in the URL (?page=2), so these are ordinary links: the back
 * button, reload and bookmarks all work, and other query parameters (search, filters) are kept.
 */
export function Pager({ page, totalPages }: { page: number; totalPages: number }) {
  const [searchParams] = useSearchParams()
  if (totalPages <= 1) return null

  const hrefFor = (target: number) => {
    const next = new URLSearchParams(searchParams)
    if (target === 1) next.delete('page')
    else next.set('page', String(target))
    const query = next.toString()
    return query ? `?${query}` : '.'
  }

  return (
    <nav aria-label="Pages" className="flex items-center justify-center gap-2">
      {page > 1 ? (
        <Button variant="outline" size="sm" asChild>
          <Link to={hrefFor(page - 1)} onClick={scrollToTop}>
            <ChevronLeftIcon aria-hidden="true" />
            Previous
          </Link>
        </Button>
      ) : (
        <Button variant="outline" size="sm" disabled>
          <ChevronLeftIcon aria-hidden="true" />
          Previous
        </Button>
      )}
      <span className="px-2 text-sm text-muted-foreground" aria-current="page">
        Page {page} of {totalPages}
      </span>
      {page < totalPages ? (
        <Button variant="outline" size="sm" asChild>
          <Link to={hrefFor(page + 1)} onClick={scrollToTop}>
            Next
            <ChevronRightIcon aria-hidden="true" />
          </Link>
        </Button>
      ) : (
        <Button variant="outline" size="sm" disabled>
          Next
          <ChevronRightIcon aria-hidden="true" />
        </Button>
      )}
    </nav>
  )
}
