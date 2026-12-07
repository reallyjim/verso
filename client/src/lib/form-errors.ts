import type { FieldValues, Path, UseFormSetError } from 'react-hook-form'
import { ApiError } from '@/api/client'

/**
 * Puts the API's validation errors (problem details `errors`, keyed by camelCase field name) onto the
 * matching form fields, so they appear next to the right input. Returns a message for everything that
 * isn't about one of the form's fields, for an alert above the form; null when every error was placed.
 */
export function applyServerErrors<T extends FieldValues>(
  error: unknown,
  setError: UseFormSetError<T>,
  fields: readonly Path<T>[],
): string | null {
  if (!(error instanceof ApiError)) {
    return 'Something went wrong. Check your connection and try again.'
  }

  const leftOver: string[] = []
  for (const [key, messages] of Object.entries(error.problem.errors ?? {})) {
    const field = fields.find((f) => f === key)
    if (field) {
      setError(field, { type: 'server', message: messages.join(' ') })
    } else {
      leftOver.push(...messages)
    }
  }

  if (leftOver.length > 0) return leftOver.join(' ')
  if (error.problem.errors && Object.keys(error.problem.errors).length > 0) return null
  return error.problem.detail ?? error.problem.title ?? error.message
}
