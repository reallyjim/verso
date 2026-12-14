import type { HTMLAttributes } from 'react'
import type { FieldValues, Path, UseFormReturn } from 'react-hook-form'
import { useFieldStatus } from '@/components/shared/use-field-status'
import { Field, FieldDescription, FieldError, FieldLabel } from '@/components/ui/field'
import { Input } from '@/components/ui/input'

interface TextFieldProps<T extends FieldValues> {
  form: UseFormReturn<T>
  name: Path<T>
  label: string
  type?: 'text' | 'email' | 'password' | 'date'
  inputMode?: HTMLAttributes<HTMLInputElement>['inputMode']
  autoComplete?: string
  /** "characters" for codes such as an ISBN, so a typed x becomes X on phone keyboards. */
  autoCapitalize?: HTMLAttributes<HTMLInputElement>['autoCapitalize']
  spellCheck?: boolean
  placeholder?: string
  description?: string
  className?: string
}

/**
 * A labelled text input wired to React Hook Form, with its error message underneath.
 *
 * `register(name)` returns the props (name, onChange, onBlur, ref) that connect the <input> to the form.
 * RHF reads the value from the DOM on submit instead of storing every keystroke in React state, which is
 * why it needs a ref.
 */
export function TextField<T extends FieldValues>({
  form,
  name,
  label,
  type = 'text',
  inputMode,
  autoComplete,
  autoCapitalize,
  spellCheck,
  placeholder,
  description,
  className,
}: TextFieldProps<T>) {
  const { id, error, errorId, descriptionId, inputProps } = useFieldStatus(form, name, Boolean(description))

  return (
    <Field data-invalid={error ? true : undefined} className={className}>
      <FieldLabel htmlFor={id}>{label}</FieldLabel>
      <Input
        type={type}
        inputMode={inputMode}
        autoComplete={autoComplete}
        autoCapitalize={autoCapitalize}
        spellCheck={spellCheck}
        placeholder={placeholder}
        {...inputProps}
        {...form.register(name)}
      />
      {description && <FieldDescription id={descriptionId}>{description}</FieldDescription>}
      <FieldError id={errorId} errors={[error]} />
    </Field>
  )
}
