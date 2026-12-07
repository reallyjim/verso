import { describe, expect, it } from 'vitest'
import { hobbit } from '@/test/book-fixtures'
import {
  bookFormSchema,
  editionChanged,
  emptyBook,
  fromCopy,
  toCopyInput,
  toEditionInput,
  type BookFormValues,
} from '@/features/books/schemas'

const valid: BookFormValues = {
  ...emptyBook,
  title: 'Dune',
  authors: [{ name: 'Frank Herbert', role: 'Author' }],
}

function errorsFor(values: BookFormValues): Record<string, string> {
  const result = bookFormSchema.safeParse(values)
  if (result.success) return {}
  return Object.fromEntries(result.error.issues.map((issue) => [issue.path.join('.'), issue.message]))
}

describe('book form schema', () => {
  it('accepts a book with just a title and an author', () => {
    expect(errorsFor(valid)).toEqual({})
  })

  it('needs an author unless the author is unknown', () => {
    const noAuthor = { ...valid, authors: [{ name: '  ', role: 'Author' as const }] }

    expect(errorsFor(noAuthor)).toHaveProperty('authors')
    expect(errorsFor({ ...noAuthor, hasUnknownAuthor: true })).toEqual({})
  })

  it('checks the shape of numbers, ISBNs and prices', () => {
    const errors = errorsFor({
      ...valid,
      title: ' ',
      isbn: '12345',
      publicationYear: '999',
      pageCount: '12.5',
      purchasePrice: '12.505',
      purchasePriceCurrency: 'dollars',
    })

    expect(Object.keys(errors).sort()).toEqual(
      ['isbn', 'pageCount', 'publicationYear', 'purchasePrice', 'purchasePriceCurrency', 'title'].sort(),
    )
    expect(
      errorsFor({ ...valid, isbn: '0-261-10221-4', publicationYear: '1937', purchasePrice: '12.5' }),
    ).toEqual({})
    expect(errorsFor({ ...valid, isbn: '0-261-10221-5' })).toHaveProperty('isbn') // wrong check digit
  })
})

describe('form values to API requests', () => {
  it('turns empty text into null and numbers into numbers', () => {
    const edition = toEditionInput({ ...valid, subtitle: ' ', publicationYear: '1965', pageCount: '' })

    expect(edition).toMatchObject({
      title: 'Dune',
      subtitle: null,
      publicationYear: 1965,
      pageCount: null,
      format: null,
    })
    expect(edition.authors).toEqual([{ name: 'Frank Herbert', role: 'Author' }])
  })

  it('drops blank author rows, and all of them for an unknown author', () => {
    const rows = [
      { name: 'Frank Herbert', role: 'Author' as const },
      { name: ' ', role: 'Editor' as const },
    ]

    expect(toEditionInput({ ...valid, authors: rows }).authors).toHaveLength(1)
    expect(toEditionInput({ ...valid, authors: rows, hasUnknownAuthor: true }).authors).toEqual([])
  })

  it('keeps signature notes only for a signed copy and upper-cases the currency', () => {
    const signed = toCopyInput({
      ...valid,
      isSigned: true,
      signedNotes: 'Inscribed',
      purchasePrice: '9.99',
      purchasePriceCurrency: 'eur',
    })
    const unsigned = toCopyInput({ ...valid, isSigned: false, signedNotes: 'Inscribed' })

    expect(signed.signedNotes).toBe('Inscribed')
    expect(signed.purchasePrice).toEqual({ amount: 9.99, currency: 'EUR' })
    expect(unsigned.signedNotes).toBeNull()
    expect(unsigned.purchasePrice).toBeNull()
  })

  it('round-trips a saved copy through the form without changing the edition', () => {
    const initial = fromCopy(hobbit)

    expect(initial.purchasePrice).toBe('12.50')
    expect(initial.version).toBe(41)
    expect(editionChanged(initial, initial)).toBe(false)
    expect(editionChanged({ ...initial, location: 'Attic' }, initial)).toBe(false)
    expect(editionChanged({ ...initial, title: 'The Hobbit (75th anniversary)' }, initial)).toBe(true)
  })
})
