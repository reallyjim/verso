import { describe, expect, it } from 'vitest'
import { emptyDefaults } from '@/features/bulk-add/schemas'
import { splitList } from '@/features/bulk-add/paste-list'
import { isSaveable, statusOf, toneFor } from '@/features/bulk-add/row-status'
import {
  deserializeSession,
  emptySession,
  serializeSession,
  sessionReducer,
  type IsbnRow,
  type Session,
  type SessionAction,
} from '@/features/bulk-add/session'

const HOBBIT = '9780547928227'
const DUNE = '9780441013593'

const run = (...actions: SessionAction[]) => actions.reduce(sessionReducer, emptySession)
const isbnRow = (session: Session, isbn13: string) =>
  session.rows.find((r): r is IsbnRow => r.kind === 'isbn' && r.isbn13 === isbn13)

describe('the bulk-add session queue', () => {
  it('adds a scanned ISBN as a new row, newest first, and remembers it as the last scan', () => {
    const session = run({ type: 'isbn', isbn13: HOBBIT, at: 0 }, { type: 'isbn', isbn13: DUNE, at: 5000 })

    expect(session.rows.map((r) => r.key)).toEqual([DUNE, HOBBIT])
    expect(isbnRow(session, HOBBIT)).toMatchObject({ quantity: 1, addAnother: false })
    expect(session.lastScan).toEqual({ key: DUNE, seq: 2 })
  })

  it('ignores the same ISBN within a second (a double trigger) and counts it as another copy later', () => {
    const doubled = run({ type: 'isbn', isbn13: HOBBIT, at: 0 }, { type: 'isbn', isbn13: HOBBIT, at: 999 })
    expect(isbnRow(doubled, HOBBIT)?.quantity).toBe(1)
    expect(doubled.lastScan?.seq).toBe(1)

    const twice = run({ type: 'isbn', isbn13: HOBBIT, at: 0 }, { type: 'isbn', isbn13: HOBBIT, at: 1000 })
    expect(twice.rows).toHaveLength(1)
    expect(isbnRow(twice, HOBBIT)?.quantity).toBe(2)
    expect(twice.lastScan).toEqual({ key: HOBBIT, seq: 2 })
  })

  it('counts a book listed twice in a paste as two copies', () => {
    const session = run(
      { type: 'isbn', isbn13: HOBBIT, at: 0, fromPaste: true },
      { type: 'isbn', isbn13: HOBBIT, at: 0, fromPaste: true },
    )

    expect(isbnRow(session, HOBBIT)?.quantity).toBe(2)
  })

  it('keeps quantities from 1 to 20', () => {
    let session = run(
      { type: 'isbn', isbn13: HOBBIT, at: 0 },
      { type: 'setQuantity', key: HOBBIT, quantity: 25 },
    )
    expect(isbnRow(session, HOBBIT)?.quantity).toBe(20)
    session = sessionReducer(session, { type: 'isbn', isbn13: HOBBIT, at: 9000 })
    expect(isbnRow(session, HOBBIT)?.quantity).toBe(20)
    session = sessionReducer(session, { type: 'setQuantity', key: HOBBIT, quantity: 0 })
    expect(isbnRow(session, HOBBIT)?.quantity).toBe(1)
  })

  it('keeps rejected input as a row until it is removed', () => {
    const session = run({ type: 'invalid', key: 'x1', raw: '4006381333931', message: 'Not a book' })
    expect(session.rows).toEqual([
      { kind: 'invalid', key: 'x1', raw: '4006381333931', message: 'Not a book' },
    ])
    expect(session.lastScan?.key).toBe('x1')

    const removed = sessionReducer(session, { type: 'remove', key: 'x1' })
    expect(removed.rows).toEqual([])
    expect(removed.lastScan).toBeNull()
  })

  it('after saving, drops the saved rows and keeps the failed ones with the reason', () => {
    const session = run(
      { type: 'isbn', isbn13: HOBBIT, at: 0 },
      { type: 'isbn', isbn13: DUNE, at: 0 },
      { type: 'saved', saved: [HOBBIT], failed: [{ key: DUNE, error: 'This edition does not exist.' }] },
    )

    expect(session.rows.map((r) => r.key)).toEqual([DUNE])
    expect(isbnRow(session, DUNE)?.saveError).toBe('This edition does not exist.')
    // Changing the row clears the old error.
    expect(
      isbnRow(sessionReducer(session, { type: 'setQuantity', key: DUNE, quantity: 2 }), DUNE)?.saveError,
    ).toBe(undefined)
  })

  it('survives a reload: ISBNs, quantities, the add-another choice and the defaults, but not rejected input', () => {
    const defaults = { ...emptyDefaults, location: 'Garage', tags: ['Box 3'] }
    const session = run(
      { type: 'isbn', isbn13: HOBBIT, at: 0 },
      { type: 'setQuantity', key: HOBBIT, quantity: 3 },
      { type: 'setAddAnother', key: HOBBIT, addAnother: true },
      { type: 'invalid', key: 'x1', raw: 'abc', message: 'Not an ISBN' },
      { type: 'setDefaults', defaults },
    )

    const restored = deserializeSession(serializeSession(session))

    expect(restored.rows).toEqual([
      { kind: 'isbn', key: HOBBIT, isbn13: HOBBIT, quantity: 3, addAnother: true, scannedAt: 0 },
    ])
    expect(restored.defaults).toEqual(defaults)
    expect(restored.lastScan).toBeNull()
  })

  it('starts empty when the stored session is missing or damaged', () => {
    expect(deserializeSession(null)).toEqual(emptySession)
    expect(deserializeSession('{not json')).toEqual(emptySession)
    expect(deserializeSession(JSON.stringify({ version: 1, rows: [{ isbn13: 'abc' }] }))).toEqual(
      emptySession,
    )
  })
})

describe('row status', () => {
  const row: IsbnRow = {
    kind: 'isbn',
    key: HOBBIT,
    isbn13: HOBBIT,
    quantity: 1,
    addAnother: false,
    scannedAt: 0,
  }
  const found = (ownedCopies: number) => ({
    isPending: false,
    isError: false,
    data: { outcome: 'Found' as const, isbn13: HOBBIT, edition: null, ownedCopies, fromCatalog: true },
  })

  it('follows the lookup', () => {
    expect(statusOf(row, { isPending: true, isError: false })).toBe('looking-up')
    expect(statusOf(row, { isPending: false, isError: true })).toBe('error')
    expect(statusOf(row, found(0))).toBe('found')
    expect(statusOf(row, found(2))).toBe('owned')
    const notFound = { ...found(0), data: { ...found(0).data, outcome: 'NotFound' as const } }
    expect(statusOf(row, notFound)).toBe('not-found')
    const unavailable = { ...found(0), data: { ...found(0).data, outcome: 'ProviderUnavailable' as const } }
    expect(statusOf(row, unavailable)).toBe('error')
  })

  it('saves owned books only when asked to, and picks a tone per outcome', () => {
    expect(isSaveable(row, 'found')).toBe(true)
    expect(isSaveable(row, 'owned')).toBe(false)
    expect(isSaveable({ ...row, addAnother: true }, 'owned')).toBe(true)
    expect(isSaveable(row, 'not-found')).toBe(false)
    expect([toneFor('found'), toneFor('owned'), toneFor('not-found'), toneFor('invalid')]).toEqual([
      'success',
      'owned',
      'problem',
      'problem',
    ])
    expect(toneFor('looking-up')).toBeNull()
  })
})

describe('splitList', () => {
  it('splits a pasted list on lines, commas and semicolons, skipping blanks', () => {
    expect(splitList(' 978-0-547-92822-7\r\n\n0441013597, 9780441013593;  \n')).toEqual([
      '978-0-547-92822-7',
      '0441013597',
      '9780441013593',
    ])
  })
})
