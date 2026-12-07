import { BookIcon } from 'lucide-react'
import { cn } from '@/lib/utils'

/**
 * The cover area of a book. Covers arrive in slice (f); until then every book shows the placeholder.
 * It is decorative next to the title, so it is hidden from screen readers.
 */
export function BookCover({ title, className }: { title: string; className?: string }) {
  return (
    <div
      aria-hidden="true"
      title={title}
      className={cn(
        'flex aspect-[2/3] w-full items-center justify-center rounded-md bg-muted text-muted-foreground',
        className,
      )}
    >
      <BookIcon className="size-8" />
    </div>
  )
}
