import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { ErrorState, LoadingState } from '@/components/shared/PageStates'
import { ConfirmDialog } from '@/components/shared/ConfirmDialog'
import { FormAlert } from '@/components/shared/FormAlert'
import { TextField } from '@/components/shared/TextField'
import { Button } from '@/components/ui/button'
import { Field, FieldGroup } from '@/components/ui/field'
import {
  useCreateLibrary,
  useDeleteLibrary,
  useLibraryList,
  useRenameLibrary,
} from '@/features/admin/hooks/useLibraries'
import { libraryNameSchema, type LibraryNameValues } from '@/features/admin/schemas'
import { applyServerErrors } from '@/lib/form-errors'
import { toast } from '@/lib/toast'
import type { components } from '@/api/generated/schema'

type Library = components['schemas']['LibrarySummary']

/** The libraries, a way to rename each, and a form to add one (docs/SPEC.md 5.1). Users are moved between them in the table above. */
export function LibrarySection() {
  const libraries = useLibraryList()

  return (
    <section aria-labelledby="libraries-heading" className="flex flex-col gap-3">
      <div>
        <h2 id="libraries-heading" className="font-heading text-xl font-semibold">
          Libraries
        </h2>
        <p className="text-sm text-muted-foreground">
          Each library has its own books and tags. Choose a user's library in the table above to move them;
          the books they added stay where they are.
        </p>
      </div>
      {libraries.isPending ? (
        <LoadingState />
      ) : libraries.isError ? (
        <ErrorState message={libraries.error.message} onRetry={() => void libraries.refetch()} />
      ) : (
        <ul className="divide-y rounded-lg border">
          {libraries.data.map((library) => (
            <LibraryRow key={library.id} library={library} />
          ))}
        </ul>
      )}
      <NewLibraryForm />
    </section>
  )
}

/** One library: its name and member count, with a Rename button that swaps the name for an inline form. */
function LibraryRow({ library }: { library: Library }) {
  // Ephemeral UI state (is the form open?) is plain useState; the name itself comes from the query.
  const [renaming, setRenaming] = useState(false)

  return (
    <li className="flex flex-wrap items-center justify-between gap-2 px-4 py-2 text-sm">
      {renaming ? (
        <RenameLibraryForm library={library} onDone={() => setRenaming(false)} />
      ) : (
        <>
          <span className="font-medium">{library.name}</span>
          <span className="flex items-center gap-3">
            <span className="text-muted-foreground">
              {library.members} {library.members === 1 ? 'member' : 'members'}
            </span>
            <span className="text-muted-foreground">
              {library.books} {library.books === 1 ? 'book' : 'books'}
            </span>
            <Button
              type="button"
              variant="outline"
              size="sm"
              aria-label={`Rename ${library.name}`}
              onClick={() => setRenaming(true)}
            >
              Rename
            </Button>
            <DeleteLibraryButton library={library} />
          </span>
        </>
      )}
    </li>
  )
}

/**
 * Only an empty library can be deleted (docs/SPEC.md 5.1): no users and no books, the Trash included. The
 * button is disabled, with the reason as its tooltip, until it is; the API refuses anyway with a 409.
 */
function DeleteLibraryButton({ library }: { library: Library }) {
  const remove = useDeleteLibrary()
  const empty = library.members === 0 && library.books === 0

  if (!empty) {
    return (
      <Button
        type="button"
        variant="outline"
        size="sm"
        disabled
        aria-label={`Delete ${library.name}`}
        title="Only an empty library can be deleted: move its users to another library and delete its books, the Trash included."
      >
        Delete
      </Button>
    )
  }

  return (
    <ConfirmDialog
      trigger={
        <Button type="button" variant="outline" size="sm" aria-label={`Delete ${library.name}`}>
          Delete
        </Button>
      }
      title={`Delete the library ${library.name}?`}
      description="It has no users and no books. Its name and tags are removed and cannot be restored."
      confirmLabel="Delete library"
      onConfirm={() =>
        remove.mutate(library.id, {
          onSuccess: () => toast({ title: 'Library deleted', description: library.name }),
          onError: (error) =>
            toast({
              variant: 'destructive',
              title: 'Could not delete the library',
              description: error.message,
            }),
        })
      }
    />
  )
}

function RenameLibraryForm({ library, onDone }: { library: Library; onDone: () => void }) {
  // defaultValues seeds the input once, when the form mounts. Because the form only exists while renaming,
  // each time it opens it starts from the library's current name, with no effect needed to sync it.
  const form = useForm<LibraryNameValues>({
    resolver: zodResolver(libraryNameSchema),
    defaultValues: { name: library.name },
  })
  const rename = useRenameLibrary()
  const [formError, setFormError] = useState<string | null>(null)

  const onSubmit = form.handleSubmit((values) => {
    setFormError(null)
    rename.mutate(
      { id: library.id, name: values.name },
      {
        onSuccess: (renamed) => {
          onDone()
          toast({ title: 'Library renamed', description: renamed.name })
        },
        onError: (error) => setFormError(applyServerErrors(error, form.setError, ['name'])),
      },
    )
  })

  return (
    <form
      aria-label={`Rename ${library.name}`}
      noValidate
      onSubmit={(event) => void onSubmit(event)}
      className="w-full"
    >
      <FieldGroup>
        <FormAlert message={formError} />
        <div className="grid gap-3 sm:grid-cols-[minmax(0,2fr)_auto] sm:items-end">
          <TextField form={form} name="name" label="New name" autoComplete="off" />
          <Field orientation="horizontal">
            <Button type="submit" size="sm" disabled={rename.isPending}>
              {rename.isPending ? 'Saving…' : 'Save'}
            </Button>
            <Button type="button" variant="outline" size="sm" onClick={onDone}>
              Cancel
            </Button>
          </Field>
        </div>
      </FieldGroup>
    </form>
  )
}

function NewLibraryForm() {
  // React Hook Form with a Zod schema, like every form here; the server's field errors (a taken name) are
  // mapped back onto the input by applyServerErrors.
  const form = useForm<LibraryNameValues>({
    resolver: zodResolver(libraryNameSchema),
    defaultValues: { name: '' },
  })
  const create = useCreateLibrary()
  const [formError, setFormError] = useState<string | null>(null)

  const onSubmit = form.handleSubmit((values) => {
    setFormError(null)
    create.mutate(values.name, {
      onSuccess: (created) => {
        form.reset()
        toast({ title: 'Library created', description: created.name })
      },
      onError: (error) => setFormError(applyServerErrors(error, form.setError, ['name'])),
    })
  })

  return (
    <form aria-label="New library" noValidate onSubmit={(event) => void onSubmit(event)}>
      <FieldGroup>
        <FormAlert message={formError} />
        <div className="grid gap-5 sm:grid-cols-[minmax(0,2fr)_auto] sm:items-end">
          <TextField form={form} name="name" label="Library name" autoComplete="off" />
          <Field>
            <Button type="submit" disabled={create.isPending} className="w-fit">
              {create.isPending ? 'Adding…' : 'Add library'}
            </Button>
          </Field>
        </div>
      </FieldGroup>
    </form>
  )
}
