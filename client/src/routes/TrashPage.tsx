import { Trash2Icon } from 'lucide-react'
import { useSearchParams } from 'react-router'
import { ConfirmDialog } from '@/components/shared/ConfirmDialog'
import { ErrorState, LoadingState } from '@/components/shared/PageStates'
import { Pager } from '@/components/shared/Pager'
import { Button } from '@/components/ui/button'
import { TrashTable } from '@/features/trash/components/TrashTable'
import { TRASH_PAGE_SIZE, useEmptyTrash, useTrashList } from '@/features/trash/hooks/useTrash'
import { toast } from '@/lib/toast'

/**
 * Trash (route "/trash", docs/SPEC.md 12.8): deleted books wait here until they are restored, deleted
 * forever, or removed automatically after the retention period. The page number is view state, so it lives
 * in the URL like the library's.
 */
export function TrashPage() {
  const [searchParams] = useSearchParams()
  const parsed = Number(searchParams.get('page') ?? 1)
  const page = Number.isInteger(parsed) && parsed >= 1 ? parsed : 1
  const trash = useTrashList(page)
  const emptyTrash = useEmptyTrash()

  return (
    <section aria-labelledby="trash-heading" className="flex flex-col gap-4">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 id="trash-heading" className="font-heading text-2xl font-semibold">
            Trash
          </h1>
          <p className="text-sm text-muted-foreground">
            Deleted books wait here before they are removed for good. Restore one to put it back exactly as it
            was.
          </p>
        </div>
        {trash.data && trash.data.total > 0 && (
          <ConfirmDialog
            trigger={
              <Button type="button" variant="destructive" disabled={emptyTrash.isPending}>
                <Trash2Icon aria-hidden="true" />
                Empty trash
              </Button>
            }
            title="Empty the Trash?"
            description={`${String(trash.data.total)} ${trash.data.total === 1 ? 'book' : 'books'} will be removed for good, with their tags, notes and photos. This cannot be undone.`}
            confirmLabel="Empty trash"
            onConfirm={() => {
              emptyTrash.mutate(undefined, {
                onSuccess: ({ deleted }) =>
                  toast({
                    title: 'Trash emptied',
                    description: `${String(deleted)} ${deleted === 1 ? 'book' : 'books'} deleted forever.`,
                  }),
                onError: (error) =>
                  toast({
                    variant: 'destructive',
                    title: 'Could not empty the Trash',
                    description: error.message,
                  }),
              })
            }}
          />
        )}
      </div>

      {trash.isPending ? (
        <LoadingState label="Loading the Trash…" />
      ) : trash.isError ? (
        <ErrorState message={trash.error.message} onRetry={() => void trash.refetch()} />
      ) : trash.data.items.length === 0 ? (
        <div className="rounded-lg border border-dashed p-10 text-center">
          <h2 className="font-heading text-lg font-semibold">The Trash is empty</h2>
          <p className="text-muted-foreground">Books you delete show up here.</p>
        </div>
      ) : (
        <>
          <TrashTable items={trash.data.items} />
          <Pager page={page} totalPages={Math.ceil(trash.data.total / TRASH_PAGE_SIZE)} />
        </>
      )}
    </section>
  )
}
