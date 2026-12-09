import { BookCover } from '@/features/books/components/BookCover'
import { StatusBadge } from '@/features/bulk-add/components/StatusBadge'
import type { RowStatus } from '@/features/bulk-add/row-status'
import type { QueueRow } from '@/features/bulk-add/session'
import type { IsbnLookupResult } from '@/features/lookup/hooks/useIsbnLookup'

interface LastScanPanelProps {
  row: QueueRow | undefined
  status: RowStatus | undefined
  lookup: IsbnLookupResult | undefined
}

/**
 * The most recent scan, large (docs/SPEC.md 8.5.5): a glance from the book to the screen should be enough.
 * `aria-live` makes screen readers announce each new result.
 */
export function LastScanPanel({ row, status, lookup }: LastScanPanelProps) {
  const edition = lookup?.edition
  return (
    <section
      aria-labelledby="last-scan-heading"
      className="rounded-lg border bg-card p-4 text-card-foreground"
    >
      <h2 id="last-scan-heading" className="text-sm font-medium text-muted-foreground">
        Last scan
      </h2>
      <div aria-live="polite" className="mt-2 flex min-h-28 items-center gap-4">
        {!row || !status ? (
          <p className="text-muted-foreground">Nothing scanned yet.</p>
        ) : (
          <>
            {row.kind === 'isbn' && (
              <BookCover
                coverId={edition?.coverImageId ?? null}
                title={edition?.title ?? row.isbn13}
                author={edition?.authors.map((a) => a.name).join(', ')}
                className="w-20 shrink-0"
              />
            )}
            <div className="flex min-w-0 flex-col gap-2">
              <StatusBadge status={status} className="self-start px-3 py-1 text-base" />
              <p className="font-heading text-xl font-semibold break-words">
                {row.kind === 'invalid' ? row.raw : (edition?.title ?? row.isbn13)}
              </p>
              {row.kind === 'invalid' ? (
                <p className="text-destructive">{row.message}</p>
              ) : (
                <p className="text-sm text-muted-foreground">
                  {edition?.authors.map((a) => a.name).join(', ')}
                  {row.quantity > 1 && ` · ${String(row.quantity)} copies`}
                </p>
              )}
            </div>
          </>
        )}
      </div>
    </section>
  )
}
