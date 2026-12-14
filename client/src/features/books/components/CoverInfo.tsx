import { RefreshCwIcon } from 'lucide-react'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { useCanEdit } from '@/features/auth/hooks/useCanEdit'
import { useRefreshEditionCover } from '@/features/books/hooks/useCoverMutations'
import type { Copy } from '@/features/books/hooks/useCopies'
import { coverSourceLabels } from '@/features/books/labels'
import { toast } from '@/lib/toast'

/**
 * Says where the cover on the detail page came from, and offers "Refresh cover" (docs/SPEC.md 10.4 and
 * 10.6). The cover is looked up in the background, so a new book shows "Looking for a cover…" for a few
 * seconds; the detail query polls (cover-polling.ts) and this note updates when the answer arrives.
 */
export function CoverInfo({ copy }: { copy: Copy }) {
  const edition = copy.edition
  const refresh = useRefreshEditionCover(edition.id)
  const canEdit = useCanEdit()

  // Your own photo replaces the edition's cover for this copy; what it came from no longer matters.
  if (copy.userCoverImageId) {
    return <p className="text-xs text-muted-foreground">Cover: your photo</p>
  }

  const pending = edition.coverStatus === 'Pending'
  // Offered when there is no cover, or only one borrowed from another edition (a better one may exist now).
  const canRefresh =
    canEdit && !pending && (edition.coverImageId === null || edition.coverSource === 'OtherEdition')

  return (
    <div className="flex flex-col items-start gap-2">
      {pending ? (
        <p role="status" className="text-xs text-muted-foreground">
          Looking for a cover…
        </p>
      ) : edition.coverImageId === null ? (
        <p className="text-xs text-muted-foreground">No cover found.</p>
      ) : (
        edition.coverSource && (
          <p className="text-xs text-muted-foreground">Cover: {coverSourceLabels[edition.coverSource]}</p>
        )
      )}
      {edition.coverSource === 'OtherEdition' && (
        <Badge variant="secondary">Cover from another edition</Badge>
      )}
      {canRefresh && (
        <Button
          variant="outline"
          size="sm"
          disabled={refresh.isPending}
          onClick={() => {
            refresh.mutate(undefined, {
              onError: (error) => {
                toast({
                  variant: 'destructive',
                  title: 'Could not look for a cover',
                  description: error.message,
                })
              },
            })
          }}
        >
          <RefreshCwIcon aria-hidden="true" />
          Refresh cover
        </Button>
      )}
    </div>
  )
}
