import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { ErrorState } from '@/components/shared/PageStates'
import { AttentionCard } from '@/features/attention/components/AttentionCard'
import {
  attentionSorts,
  checkInfo,
  checkKeys,
  effectiveSort,
  type CheckKey,
} from '@/features/attention/attention-view'
import { useAttentionCounts } from '@/features/attention/hooks/useAttention'
import { useAttentionView } from '@/features/attention/hooks/useAttentionView'
import type { CopySort, SortDirection } from '@/features/books/labels'
import { ActiveFilters } from '@/features/library/components/ActiveFilters'
import { FiltersSheet } from '@/features/library/components/FiltersSheet'
import { SearchBox } from '@/features/library/components/SearchBox'
import { SortSelect } from '@/features/library/components/SortSelect'
import { isNarrowed } from '@/features/library/library-view'
import { cn } from '@/lib/utils'

/**
 * Needs attention (route "/attention", docs/SPEC.md 12.7): five checks for gaps in the data, each a card with
 * a count that opens to the affected books. Search, filters and sort work as on the library page and narrow
 * every card; which checks are shown and which cards are open are URL state too.
 */
export function AttentionPage() {
  const { view, updateFilters, toggleCheck, setOpen, setPage, clearFilters } = useAttentionView()
  const counts = useAttentionCounts(view.filters)
  const narrowed = isNarrowed(view.filters)
  const countOf = (check: CheckKey) => counts.data?.checks.find((c) => c.check === check)?.count
  const hasChanges = narrowed || view.checks.length < checkKeys.length

  function changeOrder(order: { sort: CopySort; dir: SortDirection }) {
    // Newest first is the default, so it is left out of the URL.
    const isDefault = order.sort === 'DateAdded' && order.dir === 'Desc'
    updateFilters(isDefault ? { sort: undefined, dir: undefined } : order)
  }

  return (
    <section aria-labelledby="attention-heading" className="flex flex-col gap-4">
      <div>
        <h1 id="attention-heading" className="font-heading text-2xl font-semibold">
          Needs attention
        </h1>
        <p className="text-sm text-muted-foreground">
          Gaps worth fixing: missing covers, years and formats, signed books without notes, and possible
          duplicates.
        </p>
      </div>

      <div className="flex flex-wrap items-center gap-2">
        <SearchBox
          query={view.filters.q ?? ''}
          onSearch={(q) => {
            updateFilters({ q: q || undefined }, { replace: Boolean(q && view.filters.q) })
          }}
        />
        <FiltersSheet view={view.filters} onApply={updateFilters} />
        <div className="sm:ml-auto">
          <SortSelect
            value={effectiveSort(view.filters)}
            searching={false}
            sorts={attentionSorts}
            onChange={changeOrder}
          />
        </div>
      </div>

      <ActiveFilters view={view.filters} onChange={updateFilters} />

      <div role="group" aria-label="Checks to show" className="flex flex-wrap gap-2">
        {checkKeys.map((check) => {
          const shown = view.checks.includes(check)
          return (
            <Button
              key={check}
              type="button"
              size="sm"
              variant={shown ? 'default' : 'outline'}
              aria-pressed={shown}
              onClick={() => {
                toggleCheck(check)
              }}
            >
              {checkInfo[check].title}
            </Button>
          )
        })}
        {hasChanges && (
          <Button type="button" size="sm" variant="ghost" onClick={clearFilters}>
            Clear filters
          </Button>
        )}
      </div>

      {counts.isPending ? (
        <div className="flex flex-col gap-3">
          {view.checks.map((check) => (
            <Skeleton key={check} className="h-20 w-full" />
          ))}
        </div>
      ) : counts.isError ? (
        <ErrorState message={counts.error.message} onRetry={() => void counts.refetch()} />
      ) : (
        <div className={cn('flex flex-col gap-3', counts.isPlaceholderData && 'opacity-60')}>
          {view.checks.map((check) => (
            <AttentionCard
              key={check}
              check={check}
              count={countOf(check)}
              narrowed={narrowed}
              open={view.open.includes(check)}
              page={view.pages[check] ?? 1}
              filters={view.filters}
              onOpenChange={(open) => {
                setOpen(check, open)
              }}
              onPageChange={(page) => {
                setPage(check, page)
              }}
            />
          ))}
        </div>
      )}
    </section>
  )
}
