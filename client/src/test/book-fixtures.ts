import { http, HttpResponse } from 'msw'
import type { components } from '@/api/generated/schema'

type Copy = components['schemas']['CopyDto']
type CopySummary = components['schemas']['CopySummary']

export const hobbit: Copy = {
  id: '0193a4d2-0000-7000-8000-0000000000c1',
  version: 41,
  edition: {
    id: '0193a4d2-0000-7000-8000-0000000000e1',
    version: 17,
    isbn13: '9780261102217',
    isbn10: '0261102214',
    title: 'The Hobbit',
    subtitle: 'or There and Back Again',
    editionStatement: null,
    authors: [{ name: 'J. R. R. Tolkien', role: 'Author' }],
    hasUnknownAuthor: false,
    publisher: 'Allen & Unwin',
    publicationYear: 1937,
    pageCount: 310,
    language: 'en',
    description: 'A hobbit goes on an adventure.',
    format: 'Hardcover',
    source: 'Manual',
    coverImageId: '0193a4d2-0000-4000-8000-0000000000f1',
    coverStatus: 'Found',
    coverSource: 'OpenLibraryIsbn',
  },
  condition: 'Good',
  location: 'Study',
  isSigned: true,
  signedNotes: 'To Jim, best wishes',
  isFirstEdition: true,
  isRareCollectible: false,
  tags: ['Classics', 'Fantasy'],
  dateAcquired: '2024-05-01',
  purchasePrice: { amount: 12.5, currency: 'USD' },
  acquisitionSource: 'Book fair',
  readingStatus: 'Read',
  personalRating: 5,
  personalNotes: null,
  userCoverImageId: null,
  createdAt: '2026-12-01T10:00:00Z',
  updatedAt: '2026-12-01T10:00:00Z',
}

export function summaryOf(copy: Copy): CopySummary {
  return {
    id: copy.id,
    editionId: copy.edition.id,
    title: copy.edition.title,
    subtitle: copy.edition.subtitle,
    authors: copy.edition.authors.map((a) => a.name).join(', '),
    publicationYear: copy.edition.publicationYear,
    format: copy.edition.format,
    isSigned: copy.isSigned,
    isFirstEdition: copy.isFirstEdition,
    isRareCollectible: copy.isRareCollectible,
    readingStatus: copy.readingStatus,
    coverImageId: copy.userCoverImageId ?? copy.edition.coverImageId,
    coverStatus: copy.userCoverImageId ? 'Found' : copy.edition.coverStatus,
    coverSource: copy.userCoverImageId ? null : copy.edition.coverSource,
    createdAt: copy.createdAt,
  }
}

/** A list of `count` made-up books, as GET /api/copies returns them. */
export function manySummaries(count: number): CopySummary[] {
  return Array.from({ length: count }, (_, i) => ({
    ...summaryOf(hobbit),
    id: `0193a4d2-0000-7000-8000-${String(i).padStart(12, '0')}`,
    title: `Book ${String(i + 1)}`,
    isSigned: false,
    isFirstEdition: false,
  }))
}

export const copyList = (items: CopySummary[], total = items.length, page = 1) =>
  http.get('*/api/copies', () => HttpResponse.json({ items, total, page, pageSize: 24 }))

export const copyDetail = (copy: Copy) => http.get(`*/api/copies/${copy.id}`, () => HttpResponse.json(copy))

type IsbnLookupResult = components['schemas']['IsbnLookupResult']

/** The Hobbit as Open Library returns it from POST /api/lookup/isbn. */
export const hobbitLookup: IsbnLookupResult = {
  outcome: 'Found',
  isbn13: '9780261102217',
  edition: { ...hobbit.edition, source: 'OpenLibrary' },
  ownedCopies: 0,
  fromCatalog: false,
}

/** Answers every lookup with `result`, and records the ISBNs asked for in `asked`. */
export function lookupAnswers(result: Partial<IsbnLookupResult>, asked: string[] = []) {
  return http.post('*/api/lookup/isbn', async ({ request }) => {
    const { isbn } = (await request.json()) as { isbn: string }
    asked.push(isbn)
    return HttpResponse.json({ ...hobbitLookup, isbn13: isbn, ...result })
  })
}
