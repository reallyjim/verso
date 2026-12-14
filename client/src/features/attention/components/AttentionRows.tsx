import { Link } from 'react-router'
import { RefreshCwIcon } from 'lucide-react'
import type { components } from '@/api/generated/schema'
import { Button } from '@/components/ui/button'
import { BookCover } from '@/features/books/components/BookCover'
import { useRefreshEditionCover } from '@/features/books/hooks/useCoverMutations'
import { checkInfo, type CheckKey } from '@/features/attention/attention-view'
import { formatLabels } from '@/features/books/labels'
import { toast } from '@/lib/toast'

type CopySummary = components['schemas']['CopySummary']
type DuplicateGroup = components['schemas']['DuplicateGroup']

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

/** A set of editions that share a title and first author: each edition links to its first copy. */
export function DuplicateGroupRow({ group }: { group: DuplicateGroup }) {
  return (
    <li className="py-3">
      <p className="font-medium">{group.title}</p>
      <p className="mb-2 text-sm text-muted-foreground">{group.authors || 'Unknown author'}</p>
      <ul className="flex flex-col gap-1 border-l-2 pl-3">
        {group.editions.map((edition) => (
          <li key={edition.editionId} className="flex flex-wrap items-center justify-between gap-2 text-sm">
            <span>
              {[
                edition.isbn13 ?? 'No ISBN',
                edition.format ? formatLabels[edition.format] : null,
                edition.publicationYear,
                edition.publisher,
                `${String(edition.copies)} ${edition.copies === 1 ? 'copy' : 'copies'}`,
              ]
                .filter((part) => part !== null && part !== '')
                .join(' · ')}
            </span>
            <Link
              to={`/books/${edition.firstCopyId}`}
              className="text-primary underline-offset-4 hover:underline"
              aria-label={`View ${edition.title} (${edition.isbn13 ?? 'no ISBN'})`}
            >
              View
            </Link>
          </li>
        ))}
      </ul>
    </li>
  )
}
