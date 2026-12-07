import type { IsbnLookupResult } from '@/features/lookup/hooks/useIsbnLookup'
import type { QueueRow } from '@/features/bulk-add/session'

/** A row's state (docs/SPEC.md 8.5.3), derived each render from the row and its lookup query. */
export type RowStatus = 'looking-up' | 'found' | 'owned' | 'not-found' | 'invalid' | 'error'

export const statusLabels: Record<RowStatus, string> = {
  'looking-up': 'Looking up…',
  found: 'Found',
  owned: 'Already owned',
  'not-found': 'Not found',
  invalid: 'Invalid',
  error: 'Error',
}

/** The parts of a lookup query this needs; a TanStack Query result fits. */
export interface LookupState {
  isPending: boolean
  isError: boolean
  data?: IsbnLookupResult
}

export function statusOf(row: QueueRow, lookup: LookupState | undefined): RowStatus {
  if (row.kind === 'invalid') return 'invalid'
  if (!lookup || lookup.isPending) return 'looking-up'
  if (lookup.isError || !lookup.data) return 'error'
  switch (lookup.data.outcome) {
    case 'Found':
      return lookup.data.ownedCopies > 0 ? 'owned' : 'found'
    case 'NotFound':
      return 'not-found'
    case 'ProviderUnavailable':
      return 'error'
  }
}

/** Saved by "Save": found books, and owned ones only when the user asked for another copy. */
export function isSaveable(row: QueueRow, status: RowStatus): boolean {
  return row.kind === 'isbn' && (status === 'found' || (status === 'owned' && row.addAnother))
}

/** "Needing attention": rows that will not be saved until the user fixes or removes them. */
export function needsAttention(status: RowStatus): boolean {
  return status === 'not-found' || status === 'invalid' || status === 'error'
}

/** Which tone a finished scan plays (8.5.5); null while still looking up. */
export function toneFor(status: RowStatus): 'success' | 'owned' | 'problem' | null {
  if (status === 'looking-up') return null
  if (status === 'found') return 'success'
  if (status === 'owned') return 'owned'
  return 'problem'
}
