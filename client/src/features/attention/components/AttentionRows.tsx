import { Link } from 'react-router'
import { CheckIcon, RefreshCwIcon, Trash2Icon } from 'lucide-react'
import type { components } from '@/api/generated/schema'
import { ConfirmDialog } from '@/components/shared/ConfirmDialog'
import { Button } from '@/components/ui/button'
import { BookCover } from '@/features/books/components/BookCover'
import { useDeleteCopy } from '@/features/books/hooks/useCopyMutations'
import { useRefreshEditionCover } from '@/features/books/hooks/useCoverMutations'
import { useDismissDuplicates, useUndoDuplicateDismissal } from '@/features/attention/hooks/useAttention'
import { useRestoreCopy } from '@/features/trash/hooks/useTrash'
import { checkInfo, type CheckKey } from '@/features/attention/attention-view'
import { formatLabels } from '@/features/books/labels'
import { toast } from '@/lib/toast'

type CopySummary = components['schemas']['CopySummary']
type DuplicateGroup = components['schemas']['DuplicateGroup']
type DuplicateCopy = components['schemas']['DuplicateCopy']

/** One book that has a gap: its cover, what it is, what is missing, and a link to its edit page to fix it. */
export function AttentionRow({ check, copy }: { check: CheckKey; copy: CopySummary }) {
  return (
    <li className="flex items-center gap-3 py-3">
      <div className="w-10 shrink-0">
        <BookCover coverId={copy.coverImageId} title={copy.title} author={copy.authors} />
      </div>
      <div className="min-w-0 flex-1">
        <p className="truncate font-medium">{copy.title}</p>
        <p className="truncate text-sm text-muted-foreground">{copy.authors || 'Unknown author'}</p>
        <p className="text-sm text-muted-foreground">{checkInfo[check].problem}</p>
      </div>
      <div className="flex shrink-0 flex-wrap justify-end gap-2">
        {check === 'no-cover' && <RefreshCoverButton editionId={copy.editionId} title={copy.title} />}
        <Button asChild variant="outline" size="sm">
          <Link to={`/books/${copy.id}/edit`} aria-label={`Edit ${copy.title}`}>
            Edit
          </Link>
        </Button>
      </div>
    </li>
  )
}

/** "Refresh cover" (docs/SPEC.md 10.4) for one row: the hook is per edition, so each row has its own. */
function RefreshCoverButton({ editionId, title }: { editionId: string; title: string }) {
  const refresh = useRefreshEditionCover(editionId)
  return (
    <Button
      type="button"
      variant="outline"
      size="sm"
      aria-label={`Refresh cover for ${title}`}
      disabled={refresh.isPending}
      onClick={() => {
        refresh.mutate(undefined, {
          onError: (error) => {
            toast({ variant: 'destructive', title: 'Could not look for a cover', description: error.message })
          },
        })
      }}
    >
      <RefreshCwIcon aria-hidden="true" />
      Refresh cover
    </Button>
  )
}

function messageOf(error: unknown) {
  return error instanceof Error ? error.message : undefined
}

/** How long the "marked" and "deleted" toasts offer Undo (docs/SPEC.md 12.7 and 12.8). */
const UNDO_MS = 10_000

/**
 * A group of copies that look like one book entered twice, side by side so you can compare them and decide
 * (docs/SPEC.md 12.7). There are two ways out and no merge: "Both are real" (the copies stay, and the group
 * is hidden until another matching copy is added) or Delete on the copy you do not want (it goes to the Trash).
 */
export function DuplicateGroupRow({ group }: { group: DuplicateGroup }) {
  const dismiss = useDismissDuplicates()
  const undo = useUndoDuplicateDismissal()
  const copyIds = group.copies.map((copy) => copy.copyId)

  // mutateAsync, not mutate(..., { onSuccess }): once the decision is saved the list refreshes and this group
  // unmounts, and callbacks passed to mutate() are dropped for an unmounted component, so the toast would
  // never appear. The promise settles either way (the same reason as the delete toast on the book page).
  const onDismiss = () => {
    dismiss.mutateAsync(copyIds).then(
      () => {
        toast({
          title: 'Marked as not duplicates',
          description: group.title,
          duration: UNDO_MS,
          action: {
            label: 'Undo',
            onClick: () => {
              undo.mutateAsync(copyIds).catch((error: unknown) => {
                toast({ variant: 'destructive', title: 'Could not undo', description: messageOf(error) })
              })
            },
          },
        })
      },
      (error: unknown) => {
        toast({ variant: 'destructive', title: 'Could not save the decision', description: messageOf(error) })
      },
    )
  }

  return (
    <li className="py-3">
      <div className="mb-2 flex flex-wrap items-start justify-between gap-2">
        <div>
          <p className="font-medium">{group.title}</p>
          <p className="text-sm text-muted-foreground">{group.authors || 'Unknown author'}</p>
        </div>
        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={dismiss.isPending}
          aria-label={`${group.copies.length > 2 ? 'All are real' : 'Both are real'}: ${group.title}`}
          onClick={onDismiss}
        >
          <CheckIcon aria-hidden="true" />
          {group.copies.length > 2 ? 'All are real' : 'Both are real'}
        </Button>
      </div>
      <ul className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        {group.copies.map((copy) => (
          <DuplicateCopyCard key={copy.copyId} copy={copy} />
        ))}
      </ul>
    </li>
  )
}

/** One copy of a group: what you compare to decide which to keep, with Edit and Delete. */
function DuplicateCopyCard({ copy }: { copy: DuplicateCopy }) {
  const restore = useRestoreCopy()
  const deleteCopy = useDeleteCopy(copy.copyId)

  // mutateAsync for the same reason as in DuplicateGroupRow: this card unmounts when the list refreshes.
  const onDelete = () => {
    deleteCopy.mutateAsync().then(
      () => {
        toast({
          title: 'Book deleted',
          description: copy.title,
          duration: UNDO_MS,
          action: {
            label: 'Undo',
            onClick: () => {
              restore.mutateAsync(copy.copyId).catch((error: unknown) => {
                toast({
                  variant: 'destructive',
                  title: 'Could not restore the book',
                  description: messageOf(error),
                })
              })
            },
          },
        })
      },
      (error: unknown) => {
        toast({ variant: 'destructive', title: 'Could not delete the book', description: messageOf(error) })
      },
    )
  }

  const details: [string, string][] = [
    ['ISBN', copy.isbn13 ?? 'No ISBN'],
    ['Format', copy.format ? formatLabels[copy.format] : '—'],
    ['Year', copy.publicationYear === null ? '—' : String(copy.publicationYear)],
    ['Publisher', copy.publisher ?? '—'],
    ['Location', copy.location ?? '—'],
    ['Tags', copy.tags.length > 0 ? copy.tags.join(', ') : '—'],
    ['Added', new Date(copy.createdAt).toLocaleDateString()],
    ['Notes', copy.hasNotes ? 'Has notes' : 'None'],
  ]

  return (
    <li className="flex gap-3 rounded-md border p-3">
      <div className="w-12 shrink-0">
        <BookCover coverId={copy.coverImageId} title={copy.title} />
      </div>
      <div className="min-w-0 flex-1">
        <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-0.5 text-sm">
          {details.map(([label, value]) => (
            <div key={label} className="contents">
              <dt className="text-muted-foreground">{label}</dt>
              <dd className="min-w-0 break-words">{value}</dd>
            </div>
          ))}
        </dl>
        <div className="mt-2 flex flex-wrap gap-2">
          <Button asChild variant="outline" size="sm">
            <Link
              to={`/books/${copy.copyId}/edit`}
              aria-label={`Edit ${copy.title} (${copy.isbn13 ?? 'no ISBN'})`}
            >
              Edit
            </Link>
          </Button>
          <ConfirmDialog
            trigger={
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={deleteCopy.isPending}
                aria-label={`Delete ${copy.title} (${copy.isbn13 ?? 'no ISBN'})`}
              >
                <Trash2Icon aria-hidden="true" />
                Delete
              </Button>
            }
            title="Delete this copy?"
            description={`${copy.title} moves to the Trash. You can undo it for a few seconds, or restore it from the Trash later.`}
            confirmLabel="Delete"
            onConfirm={onDelete}
          />
        </div>
      </div>
    </li>
  )
}
