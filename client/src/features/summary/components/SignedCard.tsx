import { Link } from 'react-router'
import { Button } from '@/components/ui/button'
import { BookCover } from '@/features/books/components/BookCover'
import { SummaryCard } from '@/features/summary/components/SummaryCard'
import { percent, signedLink } from '@/features/summary/links'
import type { Summary } from '@/features/summary/hooks/useSummary'
import type { QueryState } from '@/features/summary/query-state'

/** Section 5: how many copies are signed, the six most recently added, and a link to all of them. */
export function SignedCard({ summary, query }: { summary: Summary | undefined; query: QueryState }) {
  const signed = summary?.signed
  return (
    <SummaryCard
      title="Signed books"
      description={
        summary && signed
          ? `${String(signed.count)} of ${String(summary.totalCopies)} copies (${String(percent(signed.count, summary.totalCopies))}%) are signed.`
          : undefined
      }
      status={query.status}
      error={query.error}
      onRetry={query.retry}
      empty={signed?.count === 0 && 'No signed copies yet.'}
    >
      {signed && (
        <div className="flex flex-col gap-3">
          <ul className="flex flex-col gap-1">
            {signed.recent.map((copy) => (
              <li key={copy.copyId}>
                <Link
                  to={`/books/${copy.copyId}`}
                  className="flex items-center gap-3 rounded-md p-1 hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
                >
                  <div className="w-10 shrink-0">
                    <BookCover coverId={copy.coverImageId} title={copy.title} author={copy.author} />
                  </div>
                  <span className="min-w-0 flex-1">
                    <span className="block truncate font-medium">{copy.title}</span>
                    <span className="block truncate text-muted-foreground">
                      {copy.author ?? 'Unknown author'}
                    </span>
                    {copy.signedNotesFirstLine && (
                      <span className="block truncate text-xs text-muted-foreground italic">
                        {copy.signedNotesFirstLine}
                      </span>
                    )}
                  </span>
                </Link>
              </li>
            ))}
          </ul>
          <Button asChild variant="outline" size="sm" className="self-start">
            <Link to={signedLink()}>View all signed</Link>
          </Button>
        </div>
      )}
    </SummaryCard>
  )
}
