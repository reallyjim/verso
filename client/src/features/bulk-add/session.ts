import { z } from 'zod'
import { emptyDefaults, sessionDefaultsSchema, type SessionDefaults } from '@/features/bulk-add/schemas'

/**
 * The bulk-add session (docs/SPEC.md 8.5): the queue of scanned books and the defaults for the copies.
 *
 * This is *client* state (what the user has scanned so far), not server data, so it lives in a reducer, not
 * in TanStack Query. What the server knows about each ISBN (title, cover, already owned) is not stored
 * here: each row's lookup is a query keyed by its ISBN (useQueueLookups). The reducer is a pure function,
 * (state, action) => new state, so it is tested without React, like a C# method with no side effects.
 */

export const MAX_QUANTITY = 20

/** Scanning the same ISBN again within this time is the scanner firing twice, not a second copy (8.5.3). */
export const DOUBLE_SCAN_MS = 1000

export interface IsbnRow {
  kind: 'isbn'
  /** The row's identity in the queue. An ISBN appears once; scanning it again raises its quantity. */
  key: string
  isbn13: string
  quantity: number
  /** For a book the library already has: save another copy anyway (off by default, 8.5.3). */
  addAnother: boolean
  /** When it was last scanned (ms), to spot a double trigger. */
  scannedAt: number
  /** Why saving it failed last time, from the server. */
  saveError?: string
}

/** Input that is not an ISBN. Kept in the queue so the user sees what was rejected, until removed. */
export interface InvalidRow {
  kind: 'invalid'
  key: string
  raw: string
  message: string
}

export type QueueRow = IsbnRow | InvalidRow

export interface Session {
  /** Newest first. */
  rows: QueueRow[]
  defaults: SessionDefaults
  /** The most recent scan, for the "last scan" panel and its tone. `seq` changes with every accepted scan. */
  lastScan: { key: string; seq: number } | null
}

export const emptySession: Session = { rows: [], defaults: emptyDefaults, lastScan: null }

export type SessionAction =
  /** A valid ISBN. `fromPaste` skips the double-trigger rule: a list may name a book twice on purpose. */
  | { type: 'isbn'; isbn13: string; at: number; fromPaste?: boolean }
  | { type: 'invalid'; key: string; raw: string; message: string }
  | { type: 'setQuantity'; key: string; quantity: number }
  | { type: 'setAddAnother'; key: string; addAnother: boolean }
  | { type: 'remove'; key: string }
  | { type: 'setDefaults'; defaults: SessionDefaults }
  /** After saving: rows that were saved leave the queue; failed ones stay with the reason. */
  | { type: 'saved'; saved: string[]; failed: { key: string; error: string }[] }
  | { type: 'clear' }

const clampQuantity = (quantity: number) => Math.min(Math.max(Math.round(quantity), 1), MAX_QUANTITY)

export function sessionReducer(state: Session, action: SessionAction): Session {
  switch (action.type) {
    case 'isbn': {
      const existing = state.rows.find((r): r is IsbnRow => r.kind === 'isbn' && r.isbn13 === action.isbn13)
      if (!existing) {
        const row: IsbnRow = {
          kind: 'isbn',
          key: action.isbn13,
          isbn13: action.isbn13,
          quantity: 1,
          addAnother: false,
          scannedAt: action.at,
        }
        return { ...state, rows: [row, ...state.rows], lastScan: nextScan(state, row.key) }
      }
      if (!action.fromPaste && action.at - existing.scannedAt < DOUBLE_SCAN_MS) return state
      return {
        ...state,
        rows: updateRow(state.rows, existing.key, {
          quantity: clampQuantity(existing.quantity + 1),
          scannedAt: action.at,
        }),
        lastScan: nextScan(state, existing.key),
      }
    }
    case 'invalid': {
      const row: InvalidRow = { kind: 'invalid', key: action.key, raw: action.raw, message: action.message }
      return { ...state, rows: [row, ...state.rows], lastScan: nextScan(state, row.key) }
    }
    case 'setQuantity':
      return {
        ...state,
        rows: updateRow(state.rows, action.key, { quantity: clampQuantity(action.quantity) }),
      }
    case 'setAddAnother':
      return { ...state, rows: updateRow(state.rows, action.key, { addAnother: action.addAnother }) }
    case 'remove':
      return {
        ...state,
        rows: state.rows.filter((r) => r.key !== action.key),
        lastScan: state.lastScan?.key === action.key ? null : state.lastScan,
      }
    case 'setDefaults':
      return { ...state, defaults: action.defaults }
    case 'saved': {
      const errors = new Map(action.failed.map((f) => [f.key, f.error]))
      const rows = state.rows
        .filter((r) => !action.saved.includes(r.key))
        .map((r) => (r.kind === 'isbn' && errors.has(r.key) ? { ...r, saveError: errors.get(r.key) } : r))
      const lastScan = rows.some((r) => r.key === state.lastScan?.key) ? state.lastScan : null
      return { ...state, rows, lastScan }
    }
    case 'clear':
      return emptySession
  }
}

function nextScan(state: Session, key: string) {
  return { key, seq: (state.lastScan?.seq ?? 0) + 1 }
}

function updateRow(rows: QueueRow[], key: string, changes: Partial<IsbnRow>): QueueRow[] {
  // A save error is about the row as it was; any change by the user clears it.
  return rows.map((r) =>
    r.key === key && r.kind === 'isbn' ? { ...r, saveError: undefined, ...changes } : r,
  )
}

/**
 * What goes into local storage (8.5.7): the ISBNs, quantities and defaults. Lookup results are not stored;
 * they are fetched again on reload. Rejected input is not worth keeping across a reload.
 */
const storedSessionSchema = z.object({
  version: z.literal(1),
  rows: z.array(
    z.object({
      isbn13: z.string().regex(/^97[89]\d{10}$/),
      quantity: z.number().int().min(1).max(MAX_QUANTITY),
      addAnother: z.boolean(),
    }),
  ),
  defaults: sessionDefaultsSchema.catch(emptyDefaults),
})

export function serializeSession(session: Session): string {
  return JSON.stringify({
    version: 1,
    rows: session.rows.flatMap((r) =>
      r.kind === 'isbn' ? [{ isbn13: r.isbn13, quantity: r.quantity, addAnother: r.addAnother }] : [],
    ),
    defaults: session.defaults,
  } satisfies z.input<typeof storedSessionSchema>)
}

/** Reads a stored session; anything missing, old or damaged gives an empty session rather than an error. */
export function deserializeSession(json: string | null): Session {
  if (json === null) return emptySession
  try {
    const parsed = storedSessionSchema.safeParse(JSON.parse(json))
    if (!parsed.success) return emptySession
    return {
      rows: parsed.data.rows.map((r) => ({ kind: 'isbn', key: r.isbn13, scannedAt: 0, ...r })),
      defaults: parsed.data.defaults,
      lastScan: null,
    }
  } catch {
    return emptySession
  }
}
