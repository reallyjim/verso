import { Link } from 'react-router'
import { BookCover } from '@/features/books/components/BookCover'
import { SummaryCard } from '@/features/summary/components/SummaryCard'
import type { Summary, SummaryEdition } from '@/features/summary/hooks/useSummary'
import type { QueryState } from '@/features/summary/query-state'

function EditionRow({ edition }: { edition: SummaryEdition }) {
  return (
    <li>
      <Link
        to={`/books/${edition.copyId}`}
        className="flex items-center gap-3 rounded-md p-1 hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
      >
        <div className="w-10 shrink-0">
          <BookCover coverId={edition.coverImageId} title={edition.title} author={edition.author} />
        </div>
        <span className="min-w-0 flex-1">
          <span className="block truncate font-medium">{edition.title}</span>
          <span className="block truncate text-muted-foreground">{edition.author ?? 'Unknown author'}</span>
        </span>
        <span className="text-muted-foreground tabular-nums">{edition.year}</span>
      </Link>
    </li>
  )
}

/**
 * Section 1: the five oldest and five newest editions. The two lists overlap in a small library, and both
 * are shown anyway (docs/SPEC.md 12.6). "Year" is the printing's year, which the note says.
 */
export function EditionListCard({ summary, query }: { summary: Summary | undefined; query: QueryState }) {
  const left = summary && summary.editionsWithYear < summary.editionsTotal
  return (
    <SummaryCard
      title="Oldest and newest editions"
      description={
        <>
          By the year of the edition you own, not the book’s first publication.
          {summary &&
            left &&
            ` Based on ${String(summary.editionsWithYear)} of ${String(summary.editionsTotal)} editions that have a year.`}
        </>
      }
      status={query.status}
      error={query.error}
      onRetry={query.retry}
      empty={summary && summary.oldest.length === 0 && 'No edition has a publication year yet.'}
      className="md:col-span-2"
    >
      {summary && (
        <div className="grid gap-4 sm:grid-cols-2">
          <div>
            <h3 className="mb-1 font-medium">Oldest</h3>
            <ul className="flex flex-col gap-1">
              {summary.oldest.map((edition) => (
                <EditionRow key={edition.editionId} edition={edition} />
              ))}
            </ul>
          </div>
          <div>
            <h3 className="mb-1 font-medium">Newest</h3>
            <ul className="flex flex-col gap-1">
              {summary.newest.map((edition) => (
                <EditionRow key={edition.editionId} edition={edition} />
              ))}
            </ul>
          </div>
        </div>
      )}
    </SummaryCard>
  )
}
