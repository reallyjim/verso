import { useId } from 'react'
import { useFormState, type FieldValues, type Path, type UseFormReturn } from 'react-hook-form'

/**
 * What every form field component needs: an id to link <label> and input, its current error, and the
 * aria attributes that tell screen readers the field is invalid and where its message is.
 *
 * `useFormState` subscribes the calling component to just this field's errors, so it re-renders when they
 * change (the React Compiler would otherwise skip it, since the `form` object itself never changes).
 */
export function useFieldStatus<T extends FieldValues>(
  form: UseFormReturn<T>,
  name: Path<T>,
  hasDescription = false,
) {
  const id = useId()
  const formState = useFormState({ control: form.control, name })
  const { error } = form.getFieldState(name, formState)
  const errorId = `${id}-error`
  const descriptionId = `${id}-description`
  const describedBy = [error && errorId, hasDescription && descriptionId].filter(Boolean).join(' ')

  return {
    id,
    error,
    errorId,
    descriptionId,
    inputProps: {
      id,
      'aria-invalid': error ? true : undefined,
      'aria-describedby': describedBy || undefined,
    },
  }
}
