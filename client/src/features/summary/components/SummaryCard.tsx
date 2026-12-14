import type { ReactNode } from 'react'
import { ErrorState } from '@/components/shared/PageStates'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'

interface SummaryCardProps {
  title: string
  description?: ReactNode
  /** The page's one query: each card turns it into its own loading, error and empty states. */
  status: 'pending' | 'error' | 'success'
  error?: string
  onRetry: () => void
  /** Set when the card has nothing to show, so it says so itself instead of drawing an empty chart. */
  empty?: string | false
  className?: string
  children: ReactNode
}

/**
 * One card of the Summary page. Every card handles loading, error and empty states itself (CLAUDE.md,
 * frontend rule 12), so a card that cannot draw never blanks the others. The card is a labelled region
 * (`role="region"` named by its title), which screen-reader users can jump between.
 */
export function SummaryCard({
  title,
  description,
  status,
  error,
  onRetry,
  empty,
  className,
  children,
}: SummaryCardProps) {
  return (
    <Card role="region" aria-label={title} className={className}>
      <CardHeader>
        <CardTitle className="font-heading text-base">{title}</CardTitle>
        {description && <CardDescription>{description}</CardDescription>}
      </CardHeader>
      <CardContent>
        {status === 'pending' ? (
          <div role="status" aria-label={`Loading ${title}`} className="flex flex-col gap-2">
            <Skeleton className="h-6 w-full" />
            <Skeleton className="h-6 w-4/5" />
            <Skeleton className="h-6 w-3/5" />
          </div>
        ) : status === 'error' ? (
          <ErrorState message={error ?? 'Could not load this section.'} onRetry={onRetry} />
        ) : empty ? (
          <p className="text-sm text-muted-foreground">{empty}</p>
        ) : (
          children
        )}
      </CardContent>
    </Card>
  )
}
