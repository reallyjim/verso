import { Link, useSearchParams } from 'react-router'
import { ErrorState, LoadingState } from '@/components/shared/PageStates'
import { Button } from '@/components/ui/button'
import { useCopyList } from '@/features/books/hooks/useCopies'
import { ExportForm } from '@/features/export/components/ExportForm'
import { chipsFor } from '@/features/library/active-filters'
import { isNarrowed, readView, toFilterQuery } from '@/features/library/library-view'

/**
 * Export (route "/export", docs/SPEC.md 13): download the library as JSON or CSV.
 *
 * The library page's "Export" link carries its search, filters and sort in this page's URL, read with the
 * same `readView` as the library page, so "only the current results" exports exactly what was on screen.
 * Opened from the sidebar, the URL has none and the whole library is exported.
 */
export function ExportPage() {
  const [searchParams] = useSearchParams()
  const view = readView(searchParams)
  const filters = toFilterQuery(view)
  const filterLabels = isNarrowed(view)
    ? [...(view.q ? [`Search: “${view.q}”`] : []), ...chipsFor(view).map((chip) => chip.label)]
    : []

  // Counts only: one item per page is enough to learn the total. Both are ordinary list queries, cached
  // like the library page's.
  const all = useCopyList({ page: 1, pageSize: 1 })
  const matching = useCopyList({ ...filters, page: 1, pageSize: 1 })

  return (
    <section aria-labelledby="export-heading" className="flex max-w-2xl flex-col gap-6">
      <div>
        <h1 id="export-heading" className="font-heading text-2xl font-semibold">
          Export
        </h1>
        <p className="text-sm text-muted-foreground">
          A copy of your books and their details, to keep as a backup or use elsewhere.
        </p>
      </div>

      {all.isPending ? (
        <LoadingState />
      ) : all.isError ? (
        <ErrorState message={all.error.message} onRetry={() => void all.refetch()} />
      ) : all.data.total === 0 ? (
        <div className="flex flex-col items-start gap-3 rounded-lg border border-dashed p-8">
          <p>Your library has no books yet, so there is nothing to export.</p>
          <Button asChild variant="outline">
            <Link to="/books/new">Add a book</Link>
          </Button>
        </div>
      ) : (
        <ExportForm
          filters={filters}
          filterLabels={filterLabels}
          total={all.data.total}
          matching={matching.data?.total}
        />
      )}
    </section>
  )
}
