import { RotateCcwIcon, Trash2Icon } from 'lucide-react'
import type { components } from '@/api/generated/schema'
import { ConfirmDialog } from '@/components/shared/ConfirmDialog'
import { Button } from '@/components/ui/button'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { useDeleteCopyForever, useRestoreCopy } from '@/features/trash/hooks/useTrash'
import { toast } from '@/lib/toast'

type TrashItem = components['schemas']['TrashItem']

const formatDate = (iso: string) =>
  new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' }).format(new Date(iso))

const daysLeftLabel = (days: number) =>
  days <= 0 ? 'Removed soon' : days === 1 ? '1 day left' : `${String(days)} days left`

export function TrashTable({ items }: { items: TrashItem[] }) {
  return (
    <Table aria-label="Deleted books">
      <TableHeader>
        <TableRow>
          <TableHead>Book</TableHead>
          <TableHead>Deleted by</TableHead>
          <TableHead>Deleted</TableHead>
          <TableHead>Time left</TableHead>
          <TableHead>
            <span className="sr-only">Actions</span>
          </TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {items.map((item) => (
          <TableRow key={item.copyId}>
            <TableCell>
              <span className="block font-medium">{item.title}</span>
              <span className="block text-muted-foreground">{item.author ?? 'Unknown author'}</span>
            </TableCell>
            <TableCell>{item.deletedByEmail ?? '—'}</TableCell>
            <TableCell>{formatDate(item.deletedAt)}</TableCell>
            <TableCell>{daysLeftLabel(item.daysLeft)}</TableCell>
            <TableCell className="text-right">
              <RowActions item={item} />
            </TableCell>
          </TableRow>
        ))}
      </TableBody>
    </Table>
  )
}

/** Restore, or delete forever (which asks first). */
function RowActions({ item }: { item: TrashItem }) {
  const restore = useRestoreCopy()
  const deleteForever = useDeleteCopyForever()
  const busy = restore.isPending || deleteForever.isPending

  return (
    <div className="flex justify-end gap-2">
      <Button
        type="button"
        variant="outline"
        size="sm"
        aria-label={`Restore ${item.title}`}
        disabled={busy}
        onClick={() => {
          restore.mutate(item.copyId, {
            onSuccess: () => toast({ title: 'Book restored', description: item.title }),
            onError: (error) =>
              toast({
                variant: 'destructive',
                title: 'Could not restore the book',
                description: error.message,
              }),
          })
        }}
      >
        <RotateCcwIcon aria-hidden="true" />
        Restore
      </Button>
      <ConfirmDialog
        trigger={
          <Button
            type="button"
            variant="destructive"
            size="sm"
            aria-label={`Delete ${item.title} forever`}
            disabled={busy}
          >
            <Trash2Icon aria-hidden="true" />
            Delete forever
          </Button>
        }
        title={`Delete “${item.title}” forever?`}
        description="This removes the book, its tags and notes, and your photo of it. It cannot be undone."
        confirmLabel="Delete forever"
        onConfirm={() => {
          deleteForever.mutate(item.copyId, {
            onSuccess: () => toast({ title: 'Book deleted forever', description: item.title }),
            onError: (error) =>
              toast({
                variant: 'destructive',
                title: 'Could not delete the book',
                description: error.message,
              }),
          })
        }}
      />
    </div>
  )
}
