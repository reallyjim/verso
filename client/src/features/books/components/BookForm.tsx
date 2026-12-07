import { useState } from 'react'
import { zodResolver } from '@hookform/resolvers/zod'
import { useForm, useFormState, useWatch } from 'react-hook-form'
import { Link } from 'react-router'
import { ApiError } from '@/api/client'
import { CheckboxField } from '@/components/shared/CheckboxField'
import { FormAlert } from '@/components/shared/FormAlert'
import { SelectField } from '@/components/shared/SelectField'
import { TextareaField } from '@/components/shared/TextareaField'
import { TextField } from '@/components/shared/TextField'
import { Button } from '@/components/ui/button'
import { FieldGroup, FieldLegend, FieldSet } from '@/components/ui/field'
import { AuthorsField } from '@/features/books/components/AuthorsField'
import { TagsField } from '@/features/books/components/TagsField'
import { conditionLabels, formatLabels, optionsOf, readingStatusLabels } from '@/features/books/labels'
import { bookFormFields, bookFormSchema, type BookFormValues } from '@/features/books/schemas'
import { applyServerErrors } from '@/lib/form-errors'

interface BookFormProps {
  defaultValues: BookFormValues
  submitLabel: string
  cancelTo: string
  /** Saves the book. A rejected promise (an ApiError) is shown on the form. */
  onSubmit: (values: BookFormValues, initialValues: BookFormValues) => Promise<unknown>
  /** Called instead of showing an error when the server answers 409 (someone else changed the book). */
  onConflict?: () => void
}

/**
 * The add and edit form for a book: the edition's bibliographic fields and the user's own copy.
 * The pages decide what saving means (create or update); this component owns the fields, validation and
 * error display.
 */
export function BookForm({ defaultValues, submitLabel, cancelTo, onSubmit, onConflict }: BookFormProps) {
  // defaultValues are read once, when the form mounts. To start over from new data, the page remounts
  // the form by changing its `key`.
  const form = useForm<BookFormValues>({ resolver: zodResolver(bookFormSchema), defaultValues })
  const { isSubmitting } = useFormState({ control: form.control })
  const isSigned = useWatch({ control: form.control, name: 'isSigned' })
  const [formError, setFormError] = useState<string | null>(null)

  // handleSubmit validates first; the callback only runs with valid values. While the returned promise is
  // pending, isSubmitting is true, which disables the button.
  const submit = form.handleSubmit(async (values) => {
    setFormError(null)
    try {
      await onSubmit(values, defaultValues)
    } catch (error) {
      if (error instanceof ApiError && error.status === 409 && onConflict) {
        onConflict()
        return
      }
      setFormError(applyServerErrors(error, form.setError, bookFormFields))
    }
  })

  return (
    <form onSubmit={(event) => void submit(event)} noValidate className="max-w-3xl">
      <FieldGroup>
        <FormAlert message={formError} />

        <FieldSet>
          <FieldLegend>Book</FieldLegend>
          <FieldGroup>
            <TextField form={form} name="title" label="Title" />
            <TextField form={form} name="subtitle" label="Subtitle" />
            <AuthorsField form={form} />
            <div className="grid gap-5 sm:grid-cols-2">
              <TextField
                form={form}
                name="isbn"
                label="ISBN"
                inputMode="numeric"
                description="ISBN-10 or ISBN-13; hyphens are fine."
              />
              <SelectField
                form={form}
                name="format"
                label="Format"
                options={optionsOf(formatLabels)}
                emptyLabel="Not specified"
              />
              <TextField form={form} name="publisher" label="Publisher" />
              <TextField form={form} name="publicationYear" label="Year published" inputMode="numeric" />
              <TextField
                form={form}
                name="editionStatement"
                label="Edition"
                placeholder="e.g. 2nd printing"
              />
              <TextField form={form} name="pageCount" label="Pages" inputMode="numeric" />
              <TextField form={form} name="language" label="Language" placeholder="e.g. en" />
            </div>
            <TextareaField form={form} name="description" label="Description" rows={4} />
          </FieldGroup>
        </FieldSet>

        <FieldSet>
          <FieldLegend>Your copy</FieldLegend>
          <FieldGroup>
            <div className="grid gap-5 sm:grid-cols-2">
              <SelectField
                form={form}
                name="readingStatus"
                label="Reading status"
                options={optionsOf(readingStatusLabels)}
              />
              <SelectField
                form={form}
                name="personalRating"
                label="Your rating"
                options={['1', '2', '3', '4', '5'].map((r) => ({ value: r, label: `${r} of 5` }))}
                emptyLabel="Not rated"
              />
              <SelectField
                form={form}
                name="condition"
                label="Condition"
                options={optionsOf(conditionLabels)}
                emptyLabel="Not specified"
              />
              <TextField form={form} name="location" label="Location" placeholder="Room, shelf" />
            </div>
            <div className="flex flex-col gap-3">
              <CheckboxField form={form} name="isSigned" label="Signed" />
              {isSigned && (
                <TextareaField
                  form={form}
                  name="signedNotes"
                  label="Signature notes"
                  description="Who signed it, where, and any inscription."
                />
              )}
              <CheckboxField form={form} name="isFirstEdition" label="First edition" />
              <CheckboxField form={form} name="isRareCollectible" label="Rare or collectible" />
            </div>
            <TagsField form={form} />
            <div className="grid gap-5 sm:grid-cols-2">
              <TextField form={form} name="dateAcquired" label="Date acquired" type="date" />
              <TextField
                form={form}
                name="acquisitionSource"
                label="Acquired from"
                placeholder="Shop, gift, ..."
              />
              <TextField form={form} name="purchasePrice" label="Price paid" inputMode="decimal" />
              <TextField form={form} name="purchasePriceCurrency" label="Currency" />
            </div>
            <TextareaField form={form} name="personalNotes" label="Notes" rows={4} />
          </FieldGroup>
        </FieldSet>

        <div className="flex gap-2">
          <Button type="submit" disabled={isSubmitting}>
            {isSubmitting ? 'Saving…' : submitLabel}
          </Button>
          <Button variant="outline" asChild>
            <Link to={cancelTo}>Cancel</Link>
          </Button>
        </div>
      </FieldGroup>
    </form>
  )
}
