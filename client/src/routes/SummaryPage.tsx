import { useCanEdit } from '@/features/auth/hooks/useCanEdit'
import { PlusIcon } from 'lucide-react'
import { Link } from 'react-router'
import { Button } from '@/components/ui/button'
import { AuthorsCard } from '@/features/summary/components/AuthorsCard'
import { EditionListCard } from '@/features/summary/components/EditionListCard'
import { EraCard } from '@/features/summary/components/EraCard'
import { FormatCard } from '@/features/summary/components/FormatCard'
import { SignedCard } from '@/features/summary/components/SignedCard'
import { useSummary } from '@/features/summary/hooks/useSummary'
import type { QueryState } from '@/features/summary/query-state'

/**
 * The Summary page (route "/summary", docs/SPEC.md 12.6): the shape of the library at a glance.
 *
 * One query feeds the whole page, so the cards appear together and never disagree. Each card turns that
 * query's state into its own loading, error and empty display (SummaryCard), so the page is a plain grid.
 */
export function SummaryPage() {
  const { data, status, error, refetch } = useSummary()
  const canEdit = useCanEdit()
  const query: QueryState = { status, error: error?.message, retry: () => void refetch() }

  return (
    <section aria-labelledby="summary-heading" className="flex flex-col gap-4">
      <div>
        <h1 id="summary-heading" className="font-heading text-2xl font-semibold">
          Summary
        </h1>
        {data && (
          <p className="text-sm text-muted-foreground" aria-live="polite">
            {data.totalCopies === 1 ? '1 book' : `${String(data.totalCopies)} books`}
          </p>
        )}
      </div>

      {data?.totalCopies === 0 ? (
        <div className="flex flex-col items-start gap-3 rounded-lg border border-dashed p-8">
          <h2 className="font-heading text-lg font-semibold">Nothing to summarize yet</h2>
          <p className="text-muted-foreground">Add a few books and their shape shows up here.</p>
          {canEdit && (
            <Button asChild>
              <Link to="/books/new">
                <PlusIcon aria-hidden="true" />
                Add a book
              </Link>
            </Button>
          )}
        </div>
      ) : (
        <div className="grid gap-4 md:grid-cols-2">
          <EditionListCard summary={data} query={query} />
          <AuthorsCard summary={data} query={query} />
          <FormatCard summary={data} query={query} />
          <EraCard summary={data} query={query} />
          <SignedCard summary={data} query={query} />
        </div>
      )}
    </section>
  )
}
