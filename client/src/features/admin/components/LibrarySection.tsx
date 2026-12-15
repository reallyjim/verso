import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { ErrorState, LoadingState } from '@/components/shared/PageStates'
import { FormAlert } from '@/components/shared/FormAlert'
import { TextField } from '@/components/shared/TextField'
import { Button } from '@/components/ui/button'
import { Field, FieldGroup } from '@/components/ui/field'
import { useCreateLibrary, useLibraryList } from '@/features/admin/hooks/useLibraries'
import { libraryNameSchema, type LibraryNameValues } from '@/features/admin/schemas'
import { applyServerErrors } from '@/lib/form-errors'
import { toast } from '@/lib/toast'

/** The libraries and a form to add one (docs/SPEC.md 5.1). Users are moved between them in the table above. */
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
            <li key={library.id} className="flex items-center justify-between gap-2 px-4 py-2 text-sm">
              <span className="font-medium">{library.name}</span>
              <span className="text-muted-foreground">
                {library.members} {library.members === 1 ? 'member' : 'members'}
              </span>
            </li>
          ))}
        </ul>
      )}
      <NewLibraryForm />
    </section>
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
