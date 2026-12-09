import { TriangleAlertIcon } from 'lucide-react'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
import { BookCover } from '@/features/books/components/BookCover'
import { formatLabels, sourceLabels } from '@/features/books/labels'
import type { IsbnLookupResult } from '@/features/lookup/hooks/useIsbnLookup'

type Edition = NonNullable<IsbnLookupResult['edition']>

/**
 * The book a lookup found, at a glance, before the user adds their copy (docs/SPEC.md 8.1). Warns when the
 * library already owns this edition; adding another copy is still allowed (docs/SPEC.md 5.3).
 */
export function LookupPreview({ edition, ownedCopies }: { edition: Edition; ownedCopies: number }) {
  const facts = [
    edition.publisher,
    edition.publicationYear?.toString(),
    edition.pageCount ? `${String(edition.pageCount)} pages` : null,
    edition.format ? formatLabels[edition.format] : null,
  ].filter(Boolean)
  const authors = edition.hasUnknownAuthor ? 'Author unknown' : edition.authors.map((a) => a.name).join(', ')

  return (
    <section aria-labelledby="preview-heading" className="flex max-w-3xl flex-col gap-4">
      {ownedCopies > 0 && (
        <Alert>
          <TriangleAlertIcon />
          <AlertTitle>You already own this edition</AlertTitle>
          <AlertDescription>
            Your library has {ownedCopies === 1 ? 'a copy' : `${String(ownedCopies)} copies`} of it. Adding it
            again creates another, separate copy.
          </AlertDescription>
        </Alert>
      )}
      <div className="flex gap-4 rounded-lg border bg-card p-4 text-card-foreground">
        <BookCover
          coverId={edition.coverImageId}
          title={edition.title}
          author={authors}
          className="w-20 shrink-0"
        />
        <div className="flex min-w-0 flex-col gap-1">
          <Badge variant="secondary" className="w-fit">
            {edition.source === 'Manual' ? 'From your catalog' : `From ${sourceLabels[edition.source]}`}
          </Badge>
          <h2 id="preview-heading" className="font-heading text-lg font-semibold">
            {edition.title}
            {edition.subtitle && (
              <span className="font-normal text-muted-foreground">: {edition.subtitle}</span>
            )}
          </h2>
          <p>{authors}</p>
          {facts.length > 0 && <p className="text-sm text-muted-foreground">{facts.join(' · ')}</p>}
          {/* Provider text is shown as plain text: React escapes it, so no HTML from outside ever runs. */}
          {edition.description && <p className="line-clamp-3 text-sm">{edition.description}</p>}
        </div>
      </div>
    </section>
  )
}
