import { HistoryIcon, PencilIcon, Trash2Icon } from 'lucide-react'
import { Link, useNavigate } from 'react-router'
import { ApiError } from '@/api/client'
import { ConfirmDialog } from '@/components/shared/ConfirmDialog'
import { FlagBadges } from '@/components/shared/FlagBadges'
import { ErrorState, LoadingState } from '@/components/shared/PageStates'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { CoverInfo } from '@/features/books/components/CoverInfo'
import { CoverPhotoControls } from '@/features/books/components/CoverPhotoControls'
import { ZoomableCover } from '@/features/books/components/ZoomableCover'
import { useCopy, type Copy } from '@/features/books/hooks/useCopies'
import { useDeleteCopy } from '@/features/books/hooks/useCopyMutations'
import { conditionLabels, formatLabels, readingStatusLabels, roleLabels } from '@/features/books/labels'
import { useRestoreCopy } from '@/features/trash/hooks/useTrash'
import { useCanEdit } from '@/features/auth/hooks/useCanEdit'
import { useMe } from '@/features/auth/hooks/useMe'
import { toast } from '@/lib/toast'
import { useRequiredParam } from '@/lib/use-required-param'

/** How long the "deleted" toast offers Undo (docs/SPEC.md 12.8). */
const UNDO_MS = 10_000

/** Copy detail (route "/books/:copyId"): every edition and copy field, with Edit and Delete. */
export function BookDetailPage() {
  const copyId = useRequiredParam('copyId')
  const { data: copy, isPending, isError, error, refetch } = useCopy(copyId)

  if (isPending) return <LoadingState label="Loading book…" />
  if (isError) {
    return error instanceof ApiError && error.status === 404 ? (
      <BookNotFound />
    ) : (
      <ErrorState message={error.message} onRetry={() => void refetch()} />
    )
  }
  return <BookDetail copy={copy} />
}

export function BookNotFound() {
  return (
    <section className="flex flex-col gap-2">
      <h1 className="font-heading text-2xl font-semibold">Book not found</h1>
      <p className="text-muted-foreground">It may have been deleted.</p>
      <Link to="/" className="underline underline-offset-4">
        Back to the library
      </Link>
    </section>
  )
}

function BookDetail({ copy }: { copy: Copy }) {
  const canEdit = useCanEdit()
  const isAdmin = useMe().data?.roles.includes('Admin') ?? false
  const restoreCopy = useRestoreCopy()
  const navigate = useNavigate()
  const deleteCopy = useDeleteCopy(copy.id)
  const edition = copy.edition

  const onDelete = () => {
    deleteCopy.mutate(undefined, {
      onSuccess: () => {
        // Undo (docs/SPEC.md 12.8): the toast stays for 10 seconds with a button that restores the copy.
        // `mutateAsync` is used because this page is left right away; the promise still settles after that.
        toast({
          title: 'Book deleted',
          description: edition.title,
          duration: UNDO_MS,
          action: {
            label: 'Undo',
            onClick: () => {
              restoreCopy.mutateAsync(copy.id).then(
                () => toast({ title: 'Book restored', description: edition.title }),
                (error: unknown) =>
                  toast({
                    variant: 'destructive',
                    title: 'Could not restore the book',
                    description: error instanceof Error ? error.message : undefined,
                  }),
              )
            },
          },
        })
        void navigate('/', { replace: true })
      },
      onError: (error) => {
        toast({ variant: 'destructive', title: 'Could not delete the book', description: error.message })
      },
    })
  }

  const price = copy.purchasePrice
    ? new Intl.NumberFormat(undefined, { style: 'currency', currency: copy.purchasePrice.currency }).format(
        copy.purchasePrice.amount,
      )
    : null

  // Label/value pairs for the <dl>; empty values are left out.
  const bookFacts: [string, string | number | null][] = [
    ['ISBN-13', edition.isbn13],
    ['ISBN-10', edition.isbn10],
    ['Publisher', edition.publisher],
    ['Year published', edition.publicationYear],
    ['Edition', edition.editionStatement],
    ['Format', edition.format ? formatLabels[edition.format] : null],
    ['Pages', edition.pageCount],
    ['Language', edition.language],
  ]
  const copyFacts: [string, string | number | null][] = [
    ['Reading status', readingStatusLabels[copy.readingStatus]],
    ['Your rating', copy.personalRating ? `${String(copy.personalRating)} of 5` : null],
    ['Condition', copy.condition ? conditionLabels[copy.condition] : null],
    ['Location', copy.location],
    ['Date acquired', copy.dateAcquired],
    ['Acquired from', copy.acquisitionSource],
    ['Price paid', price],
  ]

  return (
    <article className="flex max-w-4xl flex-col gap-6">
      <div className="flex flex-col gap-6 sm:flex-row">
        <div className="flex w-40 shrink-0 flex-col gap-2">
          {/* Your own photo, if you added one, is shown instead of the edition's cover. */}
          <ZoomableCover
            coverId={copy.userCoverImageId ?? edition.coverImageId}
            title={edition.title}
            author={edition.hasUnknownAuthor ? null : edition.authors.map((a) => a.name).join(', ')}
          />
          <CoverInfo copy={copy} />
          {canEdit && <CoverPhotoControls copy={copy} />}
        </div>
        <div className="flex flex-col gap-3">
          <div>
            <h1 className="font-heading text-2xl font-semibold">{edition.title}</h1>
            {edition.subtitle && <p className="text-lg text-muted-foreground">{edition.subtitle}</p>}
            <p className="mt-1">
              {edition.hasUnknownAuthor
                ? 'Author unknown'
                : edition.authors
                    .map((a) =>
                      a.role === 'Author' ? a.name : `${a.name} (${roleLabels[a.role].toLowerCase()})`,
                    )
                    .join(', ')}
            </p>
          </div>
          <FlagBadges {...copy} />
          {canEdit && (
            <div className="flex gap-2">
              <Button asChild variant="outline">
                <Link to={`/books/${copy.id}/edit`}>
                  <PencilIcon aria-hidden="true" />
                  Edit
                </Link>
              </Button>
              {/* The activity log is for Admins; this opens it filtered to this book (docs/SPEC.md 12.9). */}
              {isAdmin && (
                <Button asChild variant="outline">
                  <Link to={`/admin/activity?entityId=${copy.id}`}>
                    <HistoryIcon aria-hidden="true" />
                    History
                  </Link>
                </Button>
              )}
              <ConfirmDialog
                trigger={
                  <Button variant="destructive" disabled={deleteCopy.isPending}>
                    <Trash2Icon aria-hidden="true" />
                    Delete
                  </Button>
                }
                title="Delete this book?"
                description={`"${edition.title}" will be removed from your library. This cannot be undone.`}
                confirmLabel="Delete"
                onConfirm={onDelete}
              />
            </div>
          )}
        </div>
      </div>

      {copy.isSigned && copy.signedNotes && (
        <section aria-labelledby="signed-heading">
          <h2 id="signed-heading" className="font-heading font-semibold">
            Signature
          </h2>
          <p className="whitespace-pre-line italic">{copy.signedNotes}</p>
        </section>
      )}

      <div className="grid gap-6 md:grid-cols-2">
        <FactList title="Book" facts={bookFacts} />
        <FactList title="Your copy" facts={copyFacts} />
      </div>

      {copy.tags.length > 0 && (
        <section aria-labelledby="tags-heading" className="flex flex-col gap-2">
          <h2 id="tags-heading" className="font-heading font-semibold">
            Tags
          </h2>
          <ul className="flex flex-wrap gap-1">
            {copy.tags.map((tag) => (
              <li key={tag}>
                <Badge variant="outline">{tag}</Badge>
              </li>
            ))}
          </ul>
        </section>
      )}

      {edition.description && <TextSection title="Description" text={edition.description} />}
      {copy.personalNotes && <TextSection title="Notes" text={copy.personalNotes} />}
    </article>
  )
}

function FactList({ title, facts }: { title: string; facts: [string, string | number | null][] }) {
  const shown = facts.filter(([, value]) => value !== null && value !== '')
  return (
    <section className="flex flex-col gap-2">
      <h2 className="font-heading font-semibold">{title}</h2>
      {shown.length === 0 ? (
        <p className="text-sm text-muted-foreground">No details yet.</p>
      ) : (
        <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
          {shown.map(([label, value]) => (
            <div key={label} className="contents">
              <dt className="text-muted-foreground">{label}</dt>
              <dd>{value}</dd>
            </div>
          ))}
        </dl>
      )}
    </section>
  )
}

function TextSection({ title, text }: { title: string; text: string }) {
  return (
    <section className="flex flex-col gap-2">
      <h2 className="font-heading font-semibold">{title}</h2>
      {/* Plain text rendered as text (never as HTML): line breaks kept with CSS. */}
      <p className="whitespace-pre-line">{text}</p>
    </section>
  )
}
