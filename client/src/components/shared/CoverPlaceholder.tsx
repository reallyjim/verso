import { hashText } from '@/components/shared/hash-text'
import { cn } from '@/lib/utils'

interface CoverPlaceholderProps {
  title: string
  author?: string | null
  className?: string
}

/** The five theme colors a placeholder can take (--chart-1 to --chart-5 in styles/). */
const tones = [1, 2, 3, 4, 5] as const

/**
 * Stands in for a cover a book does not have (yet), drawing its title and author on a color derived from
 * the title (docs/SPEC.md 10.6). Nothing is stored: it is made up on every render.
 *
 * The color comes from the theme's --chart-N variables, mixed into the page background, so it follows the
 * theme and dark mode (no color is written here). The text size is in `cqw`, a unit of the container's
 * width (`@container` makes the frame the container), so it stays readable from a 48px thumbnail to the
 * 160px detail cover. The text is hidden from screen readers: the book's title is on the page next to it.
 */
export function CoverPlaceholder({ title, author, className }: CoverPlaceholderProps) {
  const tone = tones[hashText(title) % tones.length]
  return (
    <div
      aria-hidden="true"
      data-tone={tone}
      // color-mix blends two theme colors; the variable names are fixed, so this is not a free-form style.
      style={{ backgroundColor: `color-mix(in oklch, var(--chart-${String(tone)}) 30%, var(--muted))` }}
      className={cn(
        '@container aspect-[2/3] w-full shrink-0 overflow-hidden rounded-md border text-foreground',
        className,
      )}
    >
      {/* cqw resolves against the nearest *ancestor* container, never the element itself, so the padding and
          gap that use it live on this inner box (on the frame they would fall back to viewport units). */}
      <div className="flex h-full w-full flex-col justify-between gap-[4cqw] p-[8cqw]">
        <span className="line-clamp-5 font-heading text-[13cqw] leading-tight font-semibold break-words">
          {title}
        </span>
        {author && (
          <span className="line-clamp-2 text-[9cqw] leading-tight break-words opacity-80">{author}</span>
        )}
      </div>
    </div>
  )
}
