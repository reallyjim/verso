import { DownloadIcon, PlusIcon } from 'lucide-react'
import { Link } from 'react-router'
import { Pager } from '@/components/shared/Pager'
import { ErrorState } from '@/components/shared/PageStates'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { useCanEdit } from '@/features/auth/hooks/useCanEdit'
import { CopyCard } from '@/features/books/components/CopyCard'
import { useCopyList } from '@/features/books/hooks/useCopies'
import { ActiveFilters } from '@/features/library/components/ActiveFilters'
import type { CopySort, SortDirection } from '@/features/books/labels'
import { CopyTable } from '@/features/library/components/CopyTable'
import { LibraryMenu } from '@/features/library/components/LibraryMenu'
import { FiltersSheet } from '@/features/library/components/FiltersSheet'
import { SearchBox } from '@/features/library/components/SearchBox'
import { SortSelect } from '@/features/library/components/SortSelect'
import { ViewToggle } from '@/features/library/components/ViewToggle'
import { useLibraryView } from '@/features/library/hooks/useLibraryView'
import {
  effectiveSort,
  filterNames,
  isNarrowed,
  PAGE_SIZE,
  toListQuery,
  writeView,
  type LibraryView,
} from '@/features/library/library-view'

/** Clears the search and every filter, keeping sort and grid/list. */
const cleared: Partial<LibraryView> = Object.fromEntries(
  ['q', ...filterNames].map((name) => [name, undefined]),
)

/**
 * The library page (route "/"): search, filters, sort, grid or list, and pages (docs/SPEC.md 9).
 *
 * All of that is view state in the URL. `useLibraryView` reads it; every control calls `update`, which
 * changes the URL; the list query's key is derived from the URL, so TanStack Query fetches the matching
 * results. Nothing is copied into component state, so the URL and the screen cannot disagree, and reload,
 * bookmarks and the back button all just work.
 */
export function LibraryPage() {
  const { view, update } = useLibraryView()
  const canEdit = useCanEdit()
  const { data, isPending, isError, error, refetch, isPlaceholderData } = useCopyList(toListQuery(view))
  const page = view.page ?? 1
  const narrowed = isNarrowed(view)

  // Shared by the sort dropdown and the list view's column headers, so both write the URL the same way.
  function changeOrder(order: { sort: CopySort; dir: SortDirection }) {
    // The default order is left out of the URL, so "/?q=dune" stays short.
    const defaultOrder = effectiveSort({ q: view.q })
    const isDefault = order.sort === defaultOrder.sort && order.dir === defaultOrder.dir
    update(isDefault ? { sort: undefined, dir: undefined } : order)
  }

  return (
    <section aria-labelledby="library-heading" className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h1 id="library-heading" className="font-heading text-2xl font-semibold">
            Library
          </h1>
          {data && (data.total > 0 || narrowed) && (
            // aria-live: screen readers announce the new count after a search or filter change.
            <p className="text-sm text-muted-foreground" aria-live="polite">
              {narrowed
                ? `${String(data.total)} ${data.total === 1 ? 'match' : 'matches'}`
                : bookCount(data.total)}
            </p>
          )}
        </div>
        {canEdit && (
          <div className="flex gap-2">
            <Button asChild variant="outline">
              {/* Takes the search, filters and sort along, so the export page can offer "only these". */}
              <Link
                to={{
                  pathname: '/export',
                  search: writeView({ ...view, page: undefined, view: undefined }).toString(),
                }}
              >
                <DownloadIcon aria-hidden="true" />
                Export
              </Link>
            </Button>
            <Button asChild>
              <Link to="/books/new">
                <PlusIcon aria-hidden="true" />
                Add book
              </Link>
            </Button>
            <LibraryMenu />
          </div>
        )}
      </div>

      <div className="flex flex-wrap items-center gap-2">
        <SearchBox
          query={view.q ?? ''}
          // Refining a search replaces the history entry; starting or clearing one adds an entry, so the
          // back button returns to the unsearched list.
          onSearch={(q) => update({ q: q || undefined }, { replace: Boolean(q && view.q) })}
        />
        <FiltersSheet view={view} onApply={update} />
        <div className="flex flex-wrap items-center gap-2 sm:ml-auto">
          <SortSelect value={effectiveSort(view)} searching={Boolean(view.q)} onChange={changeOrder} />
          <ViewToggle
            value={view.view ?? 'grid'}
            onChange={(presentation) => update({ view: presentation, page: view.page })}
          />
        </div>
      </div>

      <ActiveFilters view={view} onChange={update} />

      {isPending ? (
        <LibrarySkeleton />
      ) : isError ? (
        <ErrorState message={error.message} onRetry={() => void refetch()} />
      ) : data.total === 0 ? (
        narrowed ? (
          <NoMatches onClear={() => update(cleared)} />
        ) : (
          <EmptyLibrary />
        )
      ) : data.items.length === 0 ? (
        <p className="text-muted-foreground">
          There is nothing on this page.{' '}
          <Button variant="link" className="h-auto p-0" onClick={() => update({})}>
            Go to the first page
          </Button>
          .
        </p>
      ) : (
        <>
          {view.view === 'list' ? (
            <CopyTable
              copies={data.items}
              busy={isPlaceholderData}
              order={effectiveSort(view)}
              onSort={changeOrder}
            />
          ) : (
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
          )}
          <Pager page={page} totalPages={Math.ceil(data.total / PAGE_SIZE)} />
        </>
      )}
    </section>
  )
}

function bookCount(total: number) {
  return `${String(total)} ${total === 1 ? 'book' : 'books'}`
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

function NoMatches({ onClear }: { onClear: () => void }) {
  return (
    <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-10 text-center">
      <h2 className="font-heading text-lg font-semibold">No matching books</h2>
      <p className="max-w-sm text-muted-foreground">
        Try other words, check the spelling, or remove a filter.
      </p>
      <Button variant="outline" onClick={onClear}>
        Clear search and filters
      </Button>
    </div>
  )
}

function EmptyLibrary() {
  const canEdit = useCanEdit()
  return (
    <div className="flex flex-col items-center gap-3 rounded-lg border border-dashed p-10 text-center">
      <h2 className="font-heading text-lg font-semibold">No books yet</h2>
      <p className="max-w-sm text-muted-foreground">
        {canEdit ? 'Add the books you own, one at a time for now.' : 'Nobody has added any books yet.'}
      </p>
      {canEdit && (
        <Button asChild>
          <Link to="/books/new">Add your first book</Link>
        </Button>
      )}
    </div>
  )
}
