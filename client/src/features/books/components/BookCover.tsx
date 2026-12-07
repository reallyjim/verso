import { useState } from 'react'
import { BookIcon } from 'lucide-react'
import { cn } from '@/lib/utils'

interface BookCoverProps {
  /** The cover's opaque ID from the API, or null for the placeholder. */
  coverId?: string | null
  title: string
  className?: string
}

/**
 * A book's cover, served by the API at /api/covers/{id} (docs/SPEC.md 10), or a placeholder when there is
 * none or it fails to load.
 *
 * The failed ID is kept in state rather than a true/false flag, so the component needs no effect to reset
 * it: when it is given a different cover (say, after a new photo), `failedId !== coverId` and it tries again.
 */
export function BookCover({ coverId, title, className }: BookCoverProps) {
  const [failedId, setFailedId] = useState<string | null>(null)
  const frame = 'aspect-[2/3] w-full rounded-md'

  if (coverId && failedId !== coverId) {
    return (
      <img
        src={`/api/covers/${coverId}`}
        alt={`Cover of ${title}`}
        loading="lazy"
        onError={() => {
          setFailedId(coverId)
        }}
        className={cn(frame, 'bg-muted object-cover', className)}
      />
    )
  }

  // The placeholder says nothing a screen reader needs, so it is hidden from them.
  return (
    <div
      aria-hidden="true"
      title={title}
      className={cn(frame, 'flex items-center justify-center bg-muted text-muted-foreground', className)}
    >
      <BookIcon className="size-8" />
    </div>
  )
}
