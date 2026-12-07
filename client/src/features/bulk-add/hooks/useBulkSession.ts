import { useEffect, useReducer } from 'react'
import { deserializeSession, serializeSession, sessionReducer } from '@/features/bulk-add/session'

/**
 * The bulk-add session, kept in local storage so a refresh does not lose a long scanning session
 * (docs/SPEC.md 8.5.7). The key includes the user's ID, so on a shared computer one person's queue is
 * never shown to another.
 *
 * `useReducer` is useState for state with several kinds of change: components `dispatch` an action
 * ({ type: 'isbn', ... }) and the pure `sessionReducer` returns the new state. The third argument reads
 * local storage once, on the first render only.
 */
export function useBulkSession(userId: string) {
  const storageKey = `verso.bulk-add.session.${userId}`
  const [session, dispatch] = useReducer(sessionReducer, storageKey, (key) =>
    deserializeSession(window.localStorage.getItem(key)),
  )

  // Local storage is outside React, so keeping it in step with the session is an effect's job.
  useEffect(() => {
    window.localStorage.setItem(storageKey, serializeSession(session))
  }, [storageKey, session])

  return [session, dispatch] as const
}
