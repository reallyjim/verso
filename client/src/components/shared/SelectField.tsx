import type { FieldValues, Path, UseFormReturn } from 'react-hook-form'
import { useFieldStatus } from '@/components/shared/use-field-status'
import { Field, FieldDescription, FieldError, FieldLabel } from '@/components/ui/field'
import { NativeSelect, NativeSelectOption } from '@/components/ui/native-select'

interface SelectFieldProps<T extends FieldValues> {
  form: UseFormReturn<T>
  name: Path<T>
  label: string
  options: { value: string; label: string }[]
  /** Adds a first option with the value "" (nothing chosen), labelled with this text. */
  emptyLabel?: string
  description?: string
}

/**
 * A labelled drop-down wired to React Hook Form. It is the browser's own <select>, styled: it works with
 * register() like a text input, and keyboards, screen readers and phones already know how to use it.
 */
export function SelectField<T extends FieldValues>({
  form,
  name,
  label,
  options,
  emptyLabel,
  description,
}: SelectFieldProps<T>) {
  const { id, error, errorId, descriptionId, inputProps } = useFieldStatus(form, name, Boolean(description))

  return (
    <Field data-invalid={error ? true : undefined}>
      <FieldLabel htmlFor={id}>{label}</FieldLabel>
      <NativeSelect className="w-full" {...inputProps} {...form.register(name)}>
        {emptyLabel !== undefined && <NativeSelectOption value="">{emptyLabel}</NativeSelectOption>}
        {options.map((option) => (
          <NativeSelectOption key={option.value} value={option.value}>
            {option.label}
          </NativeSelectOption>
        ))}
      </NativeSelect>
      {description && <FieldDescription id={descriptionId}>{description}</FieldDescription>}
      <FieldError id={errorId} errors={[error]} />
    </Field>
  )
}
