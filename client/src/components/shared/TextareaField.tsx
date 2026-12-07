import type { FieldValues, Path, UseFormReturn } from 'react-hook-form'
import { useFieldStatus } from '@/components/shared/use-field-status'
import { Field, FieldDescription, FieldError, FieldLabel } from '@/components/ui/field'
import { Textarea } from '@/components/ui/textarea'

interface TextareaFieldProps<T extends FieldValues> {
  form: UseFormReturn<T>
  name: Path<T>
  label: string
  description?: string
  rows?: number
}

/** A labelled multi-line text box wired to React Hook Form. */
export function TextareaField<T extends FieldValues>({
  form,
  name,
  label,
  description,
  rows = 3,
}: TextareaFieldProps<T>) {
  const { id, error, errorId, descriptionId, inputProps } = useFieldStatus(form, name, Boolean(description))

  return (
    <Field data-invalid={error ? true : undefined}>
      <FieldLabel htmlFor={id}>{label}</FieldLabel>
      <Textarea rows={rows} {...inputProps} {...form.register(name)} />
      {description && <FieldDescription id={descriptionId}>{description}</FieldDescription>}
      <FieldError id={errorId} errors={[error]} />
    </Field>
  )
}
