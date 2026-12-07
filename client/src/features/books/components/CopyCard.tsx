import { Link } from 'react-router'
import { BookCover } from '@/features/books/components/BookCover'
import { FlagBadges } from '@/components/shared/FlagBadges'
import type { CopySummary } from '@/features/books/hooks/useCopies'

/**
 * One book on the library page. The title is the link; its `after:` pseudo-element stretches over the
 * whole card so the card is clickable, while screen readers still hear one link named after the book.
 */
export function CopyCard({ copy }: { copy: CopySummary }) {
  return (
    <article className="group relative flex h-full flex-col gap-2 rounded-lg border bg-card p-3 text-card-foreground transition-colors focus-within:ring-3 focus-within:ring-ring/50 hover:bg-muted/50">
      <BookCover coverId={copy.coverImageId} title={copy.title} />
      <div className="flex flex-1 flex-col gap-1">
        <h2 className="line-clamp-2 font-heading text-sm leading-snug font-semibold">
          <Link to={`/books/${copy.id}`} className="outline-none after:absolute after:inset-0">
            {copy.title}
          </Link>
        </h2>
        {copy.authors && <p className="line-clamp-1 text-sm text-muted-foreground">{copy.authors}</p>}
        {copy.publicationYear && <p className="text-xs text-muted-foreground">{copy.publicationYear}</p>}
      </div>
      <FlagBadges {...copy} />
    </article>
  )
}
