import { Controller, type FieldValues, type Path, type UseFormReturn } from 'react-hook-form'
import { useFieldStatus } from '@/components/shared/use-field-status'
import { Checkbox } from '@/components/ui/checkbox'
import { Field, FieldDescription, FieldLabel } from '@/components/ui/field'

interface CheckboxFieldProps<T extends FieldValues> {
  form: UseFormReturn<T>
  name: Path<T>
  label: string
  description?: string
}

/**
 * A labelled checkbox for a boolean form value.
 *
 * The shadcn Checkbox is a Radix button, not a native <input>, so register() cannot read it from the DOM.
 * <Controller> is React Hook Form's adapter for such controls: it hands us the current `value` and an
 * `onChange` to call, making it a *controlled* component (React state drives what it shows).
 */
export function CheckboxField<T extends FieldValues>({
  form,
  name,
  label,
  description,
}: CheckboxFieldProps<T>) {
  const { id, descriptionId, inputProps } = useFieldStatus(form, name, Boolean(description))

  return (
    <Controller
      control={form.control}
      name={name}
      render={({ field }) => (
        <Field orientation="horizontal">
          <Checkbox
            {...inputProps}
            ref={field.ref}
            name={field.name}
            checked={field.value === true}
            onCheckedChange={(checked) => {
              field.onChange(checked === true)
            }}
            onBlur={field.onBlur}
          />
          <div className="grid gap-1">
            <FieldLabel htmlFor={id} className="font-normal">
              {label}
            </FieldLabel>
            {description && <FieldDescription id={descriptionId}>{description}</FieldDescription>}
          </div>
        </Field>
      )}
    />
  )
}
