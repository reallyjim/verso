import { useId } from 'react'
import { useFormState, type FieldValues, type Path, type UseFormReturn } from 'react-hook-form'
import { Field, FieldDescription, FieldError, FieldLabel } from '@/components/ui/field'
import { Input } from '@/components/ui/input'

interface TextFieldProps<T extends FieldValues> {
  form: UseFormReturn<T>
  name: Path<T>
  label: string
  type?: 'text' | 'email' | 'password'
  autoComplete?: string
  description?: string
}

/**
 * A labelled text input wired to React Hook Form, with its error message underneath.
 *
 * `register(name)` returns the props (name, onChange, onBlur, ref) that connect the <input> to the form.
 * RHF reads the value from the DOM on submit instead of storing every keystroke in React state, which is
 * why it needs a ref. `useFormState` subscribes this component to just its own field's errors, so it
 * re-renders when they change (the React Compiler would otherwise skip it, since `form` never changes).
 */
export function TextField<T extends FieldValues>({
  form,
  name,
  label,
  type = 'text',
  autoComplete,
  description,
}: TextFieldProps<T>) {
  const id = useId()
  const formState = useFormState({ control: form.control, name })
  const { error } = form.getFieldState(name, formState)
  const errorId = `${id}-error`
  const descriptionId = `${id}-description`

  return (
    <Field data-invalid={error ? true : undefined}>
      <FieldLabel htmlFor={id}>{label}</FieldLabel>
      <Input
        id={id}
        type={type}
        autoComplete={autoComplete}
        aria-invalid={error ? true : undefined}
        aria-describedby={
          [error && errorId, description && descriptionId].filter(Boolean).join(' ') || undefined
        }
        {...form.register(name)}
      />
      {description && <FieldDescription id={descriptionId}>{description}</FieldDescription>}
      <FieldError id={errorId} errors={[error]} />
    </Field>
  )
}
