import { MinusIcon, PlusIcon, Trash2Icon } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { BookCover } from '@/features/books/components/BookCover'
import { StatusBadge } from '@/features/bulk-add/components/StatusBadge'
import type { RowStatus } from '@/features/bulk-add/row-status'
import { MAX_QUANTITY, type QueueRow } from '@/features/bulk-add/session'
import type { IsbnLookupResult } from '@/features/lookup/hooks/useIsbnLookup'

interface QueueItemProps {
  row: QueueRow
  status: RowStatus
  lookup: IsbnLookupResult | undefined
  onQuantity: (quantity: number) => void
  onAddAnother: (addAnother: boolean) => void
  onRemove: () => void
  onEnterManually: () => void
  onRetry: () => void
}

/** One row of the queue with its actions (docs/SPEC.md 8.5.3). */
export function QueueItem({
  row,
  status,
  lookup,
  onQuantity,
  onAddAnother,
  onRemove,
  onEnterManually,
  onRetry,
}: QueueItemProps) {
  const edition = lookup?.edition
  const name = row.kind === 'invalid' ? row.raw : (edition?.title ?? row.isbn13)
  const ownedCopies = lookup?.ownedCopies ?? 0

  return (
    <article aria-label={name} className="flex gap-3 rounded-lg border p-3">
      {row.kind === 'isbn' && (
        <BookCover
          coverId={edition?.coverImageId ?? null}
          title={name}
          author={edition?.authors.map((a) => a.name).join(', ')}
          className="w-12 shrink-0"
        />
      )}
      <div className="flex min-w-0 flex-1 flex-col gap-1">
        <div className="flex flex-wrap items-center gap-2">
          <h3 className="font-medium break-words">{name}</h3>
          <StatusBadge status={status} />
        </div>
        {row.kind === 'invalid' ? (
          <p className="text-sm text-destructive">{row.message}</p>
        ) : (
          <>
            <p className="text-sm text-muted-foreground">
              {edition && edition.authors.length > 0 && `${edition.authors.map((a) => a.name).join(', ')} · `}
              ISBN {row.isbn13}
            </p>
            {status === 'owned' && (
              <div className="flex items-center gap-2 text-sm">
                <Checkbox
                  id={`another-${row.key}`}
                  checked={row.addAnother}
                  onCheckedChange={(checked) => onAddAnother(checked === true)}
                />
                <label htmlFor={`another-${row.key}`}>Add another copy (you have {ownedCopies})</label>
              </div>
            )}
            {status === 'not-found' && (
              <p className="text-sm text-muted-foreground">No book database knows this ISBN.</p>
            )}
            {status === 'error' && (
              <p className="text-sm text-muted-foreground">The book databases could not be reached.</p>
            )}
            {row.saveError && (
              <p role="alert" className="text-sm text-destructive">
                Not saved: {row.saveError}
              </p>
            )}
          </>
        )}
        <div className="mt-1 flex flex-wrap items-center gap-2">
          {row.kind === 'isbn' && (
            <div role="group" aria-label={`Copies of ${name}`} className="flex items-center gap-1">
              <Button
                type="button"
                variant="outline"
                size="icon-sm"
                aria-label="One copy fewer"
                disabled={row.quantity <= 1}
                onClick={() => onQuantity(row.quantity - 1)}
              >
                <MinusIcon aria-hidden="true" />
              </Button>
              <span className="min-w-14 text-center text-sm tabular-nums">
                {row.quantity} {row.quantity === 1 ? 'copy' : 'copies'}
              </span>
              <Button
                type="button"
                variant="outline"
                size="icon-sm"
                aria-label="One copy more"
                disabled={row.quantity >= MAX_QUANTITY}
                onClick={() => onQuantity(row.quantity + 1)}
              >
                <PlusIcon aria-hidden="true" />
              </Button>
            </div>
          )}
          {(status === 'not-found' || status === 'error') && (
            <Button type="button" size="sm" variant="outline" onClick={onEnterManually}>
              Enter manually
            </Button>
          )}
          {status === 'error' && (
            <Button type="button" size="sm" variant="ghost" onClick={onRetry}>
              Try again
            </Button>
          )}
          <Button type="button" size="sm" variant="ghost" className="ml-auto" onClick={onRemove}>
            <Trash2Icon aria-hidden="true" />
            Remove
          </Button>
        </div>
      </div>
    </article>
  )
}
