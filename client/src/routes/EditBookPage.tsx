import { useState } from 'react'
import { useNavigate } from 'react-router'
import { ApiError } from '@/api/client'
import { ErrorState, LoadingState } from '@/components/shared/PageStates'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { CoverInfo } from '@/features/books/components/CoverInfo'
import { BookForm } from '@/features/books/components/BookForm'
import { useCopy } from '@/features/books/hooks/useCopies'
import { useUpdateCopy } from '@/features/books/hooks/useCopyMutations'
import { editionChanged, fromCopy, toCopyInput, toEditionInput } from '@/features/books/schemas'
import { toast } from '@/lib/toast'
import { useRequiredParam } from '@/lib/use-required-param'
import { BookNotFound } from '@/routes/BookDetailPage'

/** Edit a book (route "/books/:copyId/edit"). */
export function EditBookPage() {
  const copyId = useRequiredParam('copyId')
  const navigate = useNavigate()
  const { data: copy, isPending, isError, error, refetch } = useCopy(copyId)
  const updateCopy = useUpdateCopy(copyId)
  // Ephemeral UI state: whether the last save hit a conflict, and a counter that remounts the form.
  const [conflict, setConflict] = useState(false)
  const [formKey, setFormKey] = useState(0)

  if (isPending) return <LoadingState label="Loading book…" />
  if (isError) {
    return error instanceof ApiError && error.status === 404 ? (
      <BookNotFound />
    ) : (
      <ErrorState message={error.message} onRetry={() => void refetch()} />
    )
  }

  // docs/SPEC.md 11.1: a stale write returns 409 and the client offers to reload. Reloading fetches the
  // latest copy, then changes the form's key so React mounts a fresh form with the new values.
  const reload = async () => {
    await refetch()
    setConflict(false)
    setFormKey((key) => key + 1)
  }

  return (
    <section aria-labelledby="edit-book-heading" className="flex flex-col gap-4">
      <h1 id="edit-book-heading" className="font-heading text-2xl font-semibold">
        Edit “{copy.edition.title}”
      </h1>
      {conflict && (
        <Alert variant="destructive">
          <AlertTitle>This book was changed somewhere else</AlertTitle>
          <AlertDescription>
            <p>
              Your changes were not saved. Reload to see the latest version, then make your changes again.
            </p>
            <Button variant="outline" size="sm" className="mt-2" onClick={() => void reload()}>
              Reload latest
            </Button>
          </AlertDescription>
        </Alert>
      )}
      {/* Outside the form on purpose: "Refresh cover" acts on the edition at once and is not part of "Save". */}
      <CoverInfo copy={copy} />
      <BookForm
        key={formKey}
        defaultValues={fromCopy(copy)}
        submitLabel="Save changes"
        cancelTo={`/books/${copy.id}`}
        onConflict={() => {
          setConflict(true)
        }}
        onSubmit={async (values, initial) => {
          // The version numbers come from the form, i.e. from when it was loaded, not from the latest fetch.
          const sendEdition = editionChanged(values, initial)
          const saved = await updateCopy.mutateAsync({
            version: values.version ?? copy.version,
            copy: toCopyInput(values),
            edition: sendEdition ? toEditionInput(values) : null,
            editionVersion: sendEdition ? (values.editionVersion ?? copy.edition.version) : null,
          })
          toast({ title: 'Changes saved', description: saved.edition.title })
          await navigate(`/books/${saved.id}`)
        }}
      />
    </section>
  )
}
