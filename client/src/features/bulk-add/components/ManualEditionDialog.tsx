import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm, useFormState } from 'react-hook-form'
import { FormAlert } from '@/components/shared/FormAlert'
import { SelectField } from '@/components/shared/SelectField'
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
import { FieldGroup } from '@/components/ui/field'
import { AuthorsField } from '@/features/books/components/AuthorsField'
import { useCreateEdition } from '@/features/books/hooks/useCopyMutations'
import { formatLabels, optionsOf } from '@/features/books/labels'
import {
  bookFormFields,
  bookFormSchema,
  emptyBook,
  toEditionInput,
  type BookFormValues,
} from '@/features/books/schemas'
import { applyServerErrors } from '@/lib/form-errors'

interface ManualEditionDialogProps {
  /** The ISBN being entered; null when the dialog is closed. */
  isbn13: string | null
  onClose: () => void
  /** Restores focus to the scan input when the dialog closes (docs/SPEC.md 8.5.2). */
  onCloseAutoFocus: (event: Event) => void
}

/**
 * "Enter manually" for a book no database knows (docs/SPEC.md 8.5.3). It adds the *edition* to the catalog
 * with the ISBN filled in; the copy is created later with the rest of the session, using the session
 * defaults. Saving invalidates the ISBN's lookup, which then finds the new edition, so the row turns
 * "Found" by itself: the finished book is back in the queue.
 *
 * It reuses the book form's schema and fields; the copy fields keep their blank defaults and are not shown.
 */
export function ManualEditionDialog({ isbn13, onClose, onCloseAutoFocus }: ManualEditionDialogProps) {
  return (
    <Dialog open={isbn13 !== null} onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-lg" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Enter the book</DialogTitle>
          <DialogDescription>
            ISBN {isbn13}. It joins the queue and is saved with the session defaults.
          </DialogDescription>
        </DialogHeader>
        {/* Mounted only while open, so each ISBN gets a fresh form. */}
        {isbn13 !== null && <EditionForm isbn13={isbn13} onSaved={onClose} />}
      </DialogContent>
    </Dialog>
  )
}

function EditionForm({ isbn13, onSaved }: { isbn13: string; onSaved: () => void }) {
  const form = useForm<BookFormValues>({
    resolver: zodResolver(bookFormSchema),
    defaultValues: { ...emptyBook, isbn: isbn13 },
  })
  const { isSubmitting } = useFormState({ control: form.control })
  const createEdition = useCreateEdition()
  const [formError, setFormError] = useState<string | null>(null)

  const submit = form.handleSubmit(async (values) => {
    setFormError(null)
    try {
      await createEdition.mutateAsync(toEditionInput(values))
      onSaved()
    } catch (error) {
      setFormError(applyServerErrors(error, form.setError, bookFormFields))
    }
  })

  return (
    <form onSubmit={(event) => void submit(event)} noValidate>
      <FieldGroup>
        <FormAlert message={formError} />
        <TextField form={form} name="title" label="Title" />
        <TextField form={form} name="subtitle" label="Subtitle" />
        <AuthorsField form={form} />
        <div className="grid gap-5 sm:grid-cols-2">
          <TextField form={form} name="publisher" label="Publisher" />
          <TextField form={form} name="publicationYear" label="Year published" inputMode="numeric" />
          <SelectField
            form={form}
            name="format"
            label="Format"
            options={optionsOf(formatLabels)}
            emptyLabel="Not specified"
          />
          <TextField form={form} name="pageCount" label="Pages" inputMode="numeric" />
        </div>
        <DialogFooter>
          <Button type="submit" disabled={isSubmitting}>
            Add to queue
          </Button>
        </DialogFooter>
      </FieldGroup>
    </form>
  )
}
