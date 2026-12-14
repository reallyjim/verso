import { ShareBars } from '@/features/summary/components/ShareBars'
import { SummaryCard } from '@/features/summary/components/SummaryCard'
import { authorLink } from '@/features/summary/links'
import type { Summary } from '@/features/summary/hooks/useSummary'
import type { QueryState } from '@/features/summary/query-state'

const plural = (n: number, one: string, many: string) => `${String(n)} ${n === 1 ? one : many}`

/** Section 2: the ten people with the most copies, counting Role = Author only. */
export function AuthorsCard({ summary, query }: { summary: Summary | undefined; query: QueryState }) {
  return (
    <SummaryCard
      title="Most popular authors"
      description="Ranked by copies. Editors, illustrators and translators are not counted."
      status={query.status}
      error={query.error}
      onRetry={query.retry}
      empty={summary && summary.authors.length === 0 && 'No book has an author yet.'}
    >
      {summary && (
        <ShareBars
          label="Authors by number of copies"
          bars={summary.authors.map((author) => ({
            key: author.personId,
            label: author.name,
            value: author.copies,
            detail: `${plural(author.copies, 'copy', 'copies')} · ${plural(author.editions, 'edition', 'editions')}`,
            to: authorLink(author.name),
          }))}
        />
      )}
    </SummaryCard>
  )
}
