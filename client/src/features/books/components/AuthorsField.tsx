import { PlusIcon, Trash2Icon } from 'lucide-react'
import { useFieldArray, useWatch, type UseFormReturn } from 'react-hook-form'
import { CheckboxField } from '@/components/shared/CheckboxField'
import { SelectField } from '@/components/shared/SelectField'
import { TextField } from '@/components/shared/TextField'
import { useFieldStatus } from '@/components/shared/use-field-status'
import { Button } from '@/components/ui/button'
import { FieldDescription, FieldError, FieldLegend, FieldSet } from '@/components/ui/field'
import { optionsOf, roleLabels } from '@/features/books/labels'
import type { BookFormValues } from '@/features/books/schemas'

/**
 * The ordered list of contributors, each with a name and a role, plus "Author unknown".
 *
 * `useFieldArray` manages a list inside the form: `fields` has one entry per row, each with a stable `id`
 * to use as the React key (never the index, or React mixes up rows when one is removed), and
 * `append`/`remove` change the list. Row inputs are registered as "authors.0.name", "authors.1.name", ...
 *
 * `useWatch` re-renders this component when "Author unknown" is ticked, to hide the rows. It is how a
 * form's own values drive what it shows, without copying them into separate state.
 */
export function AuthorsField({
  form,
  description,
}: {
  form: UseFormReturn<BookFormValues>
  description?: string
}) {
  const { fields, append, remove } = useFieldArray({ control: form.control, name: 'authors' })
  const hasUnknownAuthor = useWatch({ control: form.control, name: 'hasUnknownAuthor' })
  const { error, errorId } = useFieldStatus(form, 'authors')

  return (
    <FieldSet>
      <FieldLegend variant="label">Authors</FieldLegend>
      {description && <FieldDescription>{description}</FieldDescription>}
      {!hasUnknownAuthor && (
        <ol className="flex flex-col gap-3">
          {fields.map((field, index) => (
            <li
              key={field.id}
              className="grid grid-cols-[1fr_auto] items-end gap-2 sm:grid-cols-[1fr_12rem_auto]"
            >
              <TextField
                form={form}
                name={`authors.${index}.name`}
                label={`Contributor ${String(index + 1)}`}
              />
              <SelectField
                form={form}
                name={`authors.${index}.role`}
                label={`Role of contributor ${String(index + 1)}`}
                options={optionsOf(roleLabels)}
              />
              <Button
                type="button"
                variant="ghost"
                size="icon"
                aria-label={`Remove contributor ${String(index + 1)}`}
                onClick={() => {
                  remove(index)
                }}
              >
                <Trash2Icon aria-hidden="true" />
              </Button>
            </li>
          ))}
        </ol>
      )}
      {!hasUnknownAuthor && (
        <Button
          type="button"
          variant="outline"
          size="sm"
          className="w-fit"
          onClick={() => {
            append({ name: '', role: 'Author' })
          }}
        >
          <PlusIcon aria-hidden="true" />
          Add contributor
        </Button>
      )}
      <CheckboxField form={form} name="hasUnknownAuthor" label="Author unknown (anonymous work)" />
      {/* A rule about the whole list arrives at `authors.root` from the schema, or at `authors` from the server. */}
      <FieldError id={errorId} errors={[error?.root ?? error]} />
    </FieldSet>
  )
}
