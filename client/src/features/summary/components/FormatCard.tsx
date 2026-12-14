import { formatLabels } from '@/features/books/labels'
import { ShareBars } from '@/features/summary/components/ShareBars'
import { SummaryCard } from '@/features/summary/components/SummaryCard'
import { formatLink, percent } from '@/features/summary/links'
import type { Summary } from '@/features/summary/hooks/useSummary'
import type { QueryState } from '@/features/summary/query-state'

/** Section 4: copies per format with each count and percentage. Percentages are of the copies that have a format. */
export function FormatCard({ summary, query }: { summary: Summary | undefined; query: QueryState }) {
  const withFormat = summary?.formats.reduce((sum, f) => sum + f.copies, 0) ?? 0
  return (
    <SummaryCard
      title="Format mix"
      description={
        summary && withFormat < summary.totalCopies
          ? `Based on ${String(withFormat)} of ${String(summary.totalCopies)} copies that have a format.`
          : undefined
      }
      status={query.status}
      error={query.error}
      onRetry={query.retry}
      empty={summary && summary.formats.length === 0 && 'No book has a format yet.'}
    >
      {summary && (
        <ShareBars
          label="Copies by format"
          bars={summary.formats.flatMap((f) =>
            // The generated type allows a null format (the API's enum is nullable); the API never sends one here.
            f.format === null
              ? []
              : [
                  {
                    key: f.format,
                    label: formatLabels[f.format],
                    value: f.copies,
                    detail: `${String(f.copies)} · ${String(percent(f.copies, withFormat))}%`,
                    to: formatLink(f.format),
                  },
                ],
          )}
        />
      )}
    </SummaryCard>
  )
}
