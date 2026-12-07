import { PlusIcon } from 'lucide-react'
import { Link, useSearchParams } from 'react-router'
import { Pager } from '@/components/shared/Pager'
import { ErrorState } from '@/components/shared/PageStates'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { CopyCard } from '@/features/books/components/CopyCard'
import { PAGE_SIZE, useCopyList } from '@/features/books/hooks/useCopies'

/** "?page=3" as a number; anything missing or invalid means page 1. */
function pageFrom(searchParams: URLSearchParams): number {
  const page = Number(searchParams.get('page'))
  return Number.isInteger(page) && page > 1 ? page : 1
}

/**
 * The library page (route "/"): the user's books as a grid of cards, newest first, a page at a time.
 * View state (the page) lives in the URL and is read here with useSearchParams; the query key is derived
 * from it, so changing the URL is all it takes to show another page. Search, filters, sort and the list
 * view arrive in slice (g).
 */
export function LibraryPage() {
  const [searchParams] = useSearchParams()
  const page = pageFrom(searchParams)
  const { data, isPending, isError, error, refetch, isPlaceholderData } = useCopyList({ page })

  return (
    <section aria-labelledby="library-heading" className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h1 id="library-heading" className="font-heading text-2xl font-semibold">
            Library
          </h1>
          {data && data.total > 0 && (
            <p className="text-sm text-muted-foreground">
              {data.total} {data.total === 1 ? 'book' : 'books'}
            </p>
          )}
        </div>
        <Button asChild>
          <Link to="/books/new">
            <PlusIcon aria-hidden="true" />
            Add book
          </Link>
        </Button>
      </div>

      {isPending ? (
        <LibrarySkeleton />
      ) : isError ? (
        <ErrorState message={error.message} onRetry={() => void refetch()} />
      ) : data.total === 0 ? (
        <EmptyLibrary />
      ) : data.items.length === 0 ? (
        <p className="text-muted-foreground">
          There is nothing on this page.{' '}
          <Link to="." className="underline underline-offset-4">
            Go to the first page
          </Link>
          .
        </p>
      ) : (
        <>
          <ul
            aria-label="Books"
            aria-busy={isPlaceholderData}
            className="grid grid-cols-2 gap-4 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-6"
          >
            {data.items.map((copy) => (
              <li key={copy.id}>
                <CopyCard copy={copy} />
              </li>
            ))}
          </ul>
          <Pager page={page} totalPages={Math.ceil(data.total / PAGE_SIZE)} />
        </>
      )}
    </section>
  )
}

function LibrarySkeleton() {
  return (
    <div role="status" className="grid grid-cols-2 gap-4 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-6">
      <span className="sr-only">Loading books…</span>
      {Array.from({ length: 12 }, (_, i) => (
        <div key={i} className="flex flex-col gap-2 rounded-lg border p-3">
          <Skeleton className="aspect-[2/3] w-full" />
          <Skeleton className="h-4 w-3/4" />
          <Skeleton className="h-3 w-1/2" />
        </div>
      ))}
    </div>
  )
}

function EmptyLibrary() {
  return (
    <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-10 text-center">
      <h2 className="font-heading text-lg font-semibold">No books yet</h2>
      <p className="max-w-sm text-muted-foreground">Add the books you own, one at a time for now.</p>
      <Button asChild>
        <Link to="/books/new">Add your first book</Link>
      </Button>
    </div>
  )
}
