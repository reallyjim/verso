import { useState } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { Link } from 'react-router'
import type { components } from '@/api/generated/schema'
import { ConfirmDialog } from '@/components/shared/ConfirmDialog'
import { FormAlert } from '@/components/shared/FormAlert'
import { TextField } from '@/components/shared/TextField'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'
import { Field, FieldGroup } from '@/components/ui/field'
import { NativeSelect, NativeSelectOption } from '@/components/ui/native-select'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { useDeleteTag, useMergeTag, useRenameTag } from '@/features/admin/hooks/useAdminTags'
import { tagNameSchema, type TagNameValues } from '@/features/admin/schemas'
import { applyServerErrors } from '@/lib/form-errors'
import { toast } from '@/lib/toast'

type TagSummary = components['schemas']['TagSummary']

const booksLabel = (count: number) => `${String(count)} ${count === 1 ? 'book' : 'books'}`

interface TagTableProps {
  /** The tags to show (already searched and sorted). */
  tags: TagSummary[]
  /** Every tag, for choosing what to merge into. */
  allTags: TagSummary[]
}

export function TagTable({ tags, allTags }: TagTableProps) {
  return (
    <Table aria-label="Tags">
      <TableHeader>
        <TableRow>
          <TableHead>Tag</TableHead>
          <TableHead>Books</TableHead>
          <TableHead>
            <span className="sr-only">Actions</span>
          </TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {tags.map((tag) => (
          <TagRow key={tag.id} tag={tag} allTags={allTags} />
        ))}
      </TableBody>
    </Table>
  )
}

/** One tag: its name and book count, with Rename, Merge and Delete. Rename swaps the name for an inline form. */
function TagRow({ tag, allTags }: { tag: TagSummary; allTags: TagSummary[] }) {
  // Whether the rename form is open is ephemeral UI state, so useState and not the URL.
  const [renaming, setRenaming] = useState(false)

  return (
    <TableRow>
      <TableCell className="font-medium">
        {renaming ? (
          <RenameTagForm tag={tag} onDone={() => setRenaming(false)} />
        ) : (
          // The books of a tag are one click away: the library page filtered by it.
          <Link
            to={{ pathname: '/', search: new URLSearchParams({ tag: tag.name }).toString() }}
            className="underline-offset-4 hover:underline"
          >
            {tag.name}
          </Link>
        )}
      </TableCell>
      <TableCell className="align-top">{booksLabel(tag.books)}</TableCell>
      <TableCell className="text-right align-top">
        {!renaming && (
          <div className="flex flex-wrap justify-end gap-2">
            <Button
              type="button"
              variant="outline"
              size="sm"
              aria-label={`Rename ${tag.name}`}
              onClick={() => setRenaming(true)}
            >
              Rename
            </Button>
            <MergeTagDialog tag={tag} others={allTags.filter((t) => t.id !== tag.id)} />
            <DeleteTagButton tag={tag} />
          </div>
        )}
      </TableCell>
    </TableRow>
  )
}

function RenameTagForm({ tag, onDone }: { tag: TagSummary; onDone: () => void }) {
  // defaultValues seeds the input once, when the form mounts; it only exists while renaming, so it always
  // starts from the tag's current name (no useEffect needed to reset it).
  const form = useForm<TagNameValues>({
    resolver: zodResolver(tagNameSchema),
    defaultValues: { name: tag.name },
  })
  const rename = useRenameTag()
  const [formError, setFormError] = useState<string | null>(null)

  const onSubmit = form.handleSubmit((values) => {
    setFormError(null)
    rename.mutate(
      { id: tag.id, name: values.name },
      {
        onSuccess: (renamed) => {
          onDone()
          toast({ title: 'Tag renamed', description: renamed.name })
        },
        onError: (error) => setFormError(applyServerErrors(error, form.setError, ['name'])),
      },
    )
  })

  return (
    <form aria-label={`Rename ${tag.name}`} noValidate onSubmit={(event) => void onSubmit(event)}>
      <FieldGroup>
        <FormAlert message={formError} />
        <TextField form={form} name="name" label="New name" autoComplete="off" />
        <Field orientation="horizontal">
          <Button type="submit" size="sm" disabled={rename.isPending}>
            {rename.isPending ? 'Saving…' : 'Save'}
          </Button>
          <Button type="button" variant="outline" size="sm" onClick={onDone}>
            Cancel
          </Button>
        </Field>
      </FieldGroup>
    </form>
  )
}

/** Choose another tag and move every book of this one onto it. The dialog explains it, so it is the confirmation. */
function MergeTagDialog({ tag, others }: { tag: TagSummary; others: TagSummary[] }) {
  const [open, setOpen] = useState(false)
  const [targetId, setTargetId] = useState('')
  const merge = useMergeTag()
  const target = others.find((t) => t.id === targetId)

  function close() {
    setOpen(false)
    setTargetId('')
  }

  return (
    <>
      <Button
        type="button"
        variant="outline"
        size="sm"
        aria-label={`Merge ${tag.name}`}
        disabled={others.length === 0}
        onClick={() => setOpen(true)}
      >
        Merge
      </Button>
      <Dialog open={open} onOpenChange={(next) => (next ? setOpen(true) : close())}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Merge the tag {tag.name}</DialogTitle>
            <DialogDescription>
              Every book tagged {tag.name} ({booksLabel(tag.books)}) gets the tag you choose instead, and{' '}
              {tag.name} is deleted. This cannot be undone.
            </DialogDescription>
          </DialogHeader>
          <Field>
            <label htmlFor={`merge-${tag.id}`} className="text-sm font-medium">
              Merge into
            </label>
            <NativeSelect
              id={`merge-${tag.id}`}
              value={targetId}
              onChange={(event) => setTargetId(event.target.value)}
              className="w-full"
            >
              <NativeSelectOption value="">Choose a tag…</NativeSelectOption>
              {others.map((other) => (
                <NativeSelectOption key={other.id} value={other.id}>
                  {other.name} ({booksLabel(other.books)})
                </NativeSelectOption>
              ))}
            </NativeSelect>
          </Field>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={close}>
              Cancel
            </Button>
            <Button
              type="button"
              variant="destructive"
              disabled={!target || merge.isPending}
              onClick={() => {
                if (!target) return
                merge.mutate(
                  { id: tag.id, targetId: target.id },
                  {
                    onSuccess: () => {
                      close()
                      toast({ title: 'Tags merged', description: `${tag.name} is now ${target.name}.` })
                    },
                    onError: (error) =>
                      toast({
                        variant: 'destructive',
                        title: 'Could not merge the tags',
                        description: error.message,
                      }),
                  },
                )
              }}
            >
              {merge.isPending ? 'Merging…' : 'Merge tags'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  )
}

function DeleteTagButton({ tag }: { tag: TagSummary }) {
  const remove = useDeleteTag()
  return (
    <ConfirmDialog
      trigger={
        <Button type="button" variant="outline" size="sm" aria-label={`Delete ${tag.name}`}>
          Delete
        </Button>
      }
      title={`Delete the tag ${tag.name}?`}
      description={
        tag.books === 0
          ? 'No book has this tag. It is removed from the list and from the tag suggestions.'
          : `It is taken off ${booksLabel(tag.books)}. The books stay. This cannot be undone.`
      }
      confirmLabel="Delete tag"
      onConfirm={() =>
        remove.mutate(tag.id, {
          onSuccess: () => toast({ title: 'Tag deleted', description: tag.name }),
          onError: (error) =>
            toast({ variant: 'destructive', title: 'Could not delete the tag', description: error.message }),
        })
      }
    />
  )
}
