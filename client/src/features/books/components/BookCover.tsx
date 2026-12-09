import { useState } from 'react'
import { CoverPlaceholder } from '@/components/shared/CoverPlaceholder'
import { cn } from '@/lib/utils'

interface BookCoverProps {
  /** The cover's opaque ID from the API, or null for the placeholder. */
  coverId?: string | null
  title: string
  /** Shown on the placeholder, which has no cover to draw. */
  author?: string | null
  className?: string
}

/**
 * A book's cover, served by the API at /api/covers/{id} (docs/SPEC.md 10), or a generated placeholder when
 * there is none yet (a cover is looked up in the background), none exists, or it fails to load.
 *
 * The failed ID is kept in state rather than a true/false flag, so the component needs no effect to reset
 * it: when it is given a different cover (say, after a new photo, or the real cover replacing a cover from
 * another edition), `failedId !== coverId` and it tries again.
 */
export function BookCover({ coverId, title, author, className }: BookCoverProps) {
  const [failedId, setFailedId] = useState<string | null>(null)

  if (coverId && failedId !== coverId) {
    return (
      <img
        src={`/api/covers/${coverId}`}
        alt={`Cover of ${title}`}
        loading="lazy"
        onError={() => {
          setFailedId(coverId)
        }}
        className={cn('aspect-[2/3] w-full rounded-md bg-muted object-cover', className)}
      />
    )
  }

  return <CoverPlaceholder title={title} author={author} className={className} />
}
