import type { components, operations } from '@/api/generated/schema'
import type { CopySort, SortDirection } from '@/features/books/labels'
import {
  defaultDirection,
  readView,
  toFilterQuery,
  writeView,
  type FilterQuery,
  type LibraryView,
} from '@/features/library/library-view'

type AttentionCheckQuery = NonNullable<operations['GetAttentionCheck']['parameters']['query']>

/** The checks, in the order the cards appear. The keys are the API's (docs/SPEC.md 12.7). */
export const checkKeys = [
  'no-cover',
  'no-year',
  'no-format',
  'signed-no-notes',
  'possible-duplicates',
] as const

export type CheckKey = (typeof checkKeys)[number]

export const checkInfo: Record<CheckKey, { title: string; explanation: string; problem: string }> = {
  'no-cover': {
    title: 'No cover',
    explanation: 'No cover could be found, and you have not added a photo.',
    problem: 'No cover found',
  },
  'no-year': {
    title: 'No publication year',
    explanation: 'The edition has no year, so it is missing from the Summary’s eras.',
    problem: 'No publication year',
  },
  'no-format': {
    title: 'No format',
    explanation:
      'Hardcover, paperback and so on is not set. You have the book, so set it from its edit page.',
    problem: 'No format',
  },
  'signed-no-notes': {
    title: 'Signed, but no notes',
    explanation: 'Marked as signed, but nothing says who signed it or where.',
    problem: 'Signed, no notes',
  },
  'possible-duplicates': {
    title: 'Possible duplicates',
    explanation:
      'Books that look like one book entered twice: the same edition owned twice, or records without an ISBN that share a title, first author and format. Different ISBNs never match. Compare the copies, then keep both or delete one.',
    problem: 'Possible duplicate',
  },
}

/** The sorts the page offers (docs/SPEC.md 12.7); the API refuses the library list's other sorts here. */
export const attentionSorts: CopySort[] = ['Title', 'Author', 'PublicationYear', 'DateAdded']

export const ATTENTION_PAGE_SIZE = 10

/**
 * The Needs attention page's view state (docs/SPEC.md 12.7), all in the URL like the library's: the library
 * list's search and filters and a sort (read and written by the library's own `readView` and `writeView`,
 * so the filter controls are reused as they are), plus which checks are shown (`checks`), which cards are
 * open (`open`) and each open card's page (`page.<check>`).
 */
export interface AttentionView {
  /** Search, filters and sort. Its own `page` and `view` are not used here. */
  filters: LibraryView
  /** The checks to show; all of them when the URL does not say. */
  checks: CheckKey[]
  open: CheckKey[]
  pages: Partial<Record<CheckKey, number>>
}

const isCheckKey = (value: string): value is CheckKey => (checkKeys as readonly string[]).includes(value)

/** A comma-separated list of known checks, in the cards' order, with unknown or repeated entries dropped. */
function readChecks(value: string | null): CheckKey[] {
  const wanted = new Set((value ?? '').split(',').filter(isCheckKey))
  return checkKeys.filter((key) => wanted.has(key))
}

export function readAttentionView(searchParams: URLSearchParams): AttentionView {
  const filters = readView(searchParams)
  filters.page = undefined
  filters.view = undefined
  const shown = readChecks(searchParams.get('checks'))
  const pages: AttentionView['pages'] = {}
  for (const key of checkKeys) {
    const page = Number(searchParams.get(`page.${key}`))
    if (Number.isInteger(page) && page >= 2) pages[key] = page
  }
  return {
    filters,
    checks: shown.length > 0 ? shown : [...checkKeys],
    open: readChecks(searchParams.get('open')),
    pages,
  }
}

/** Writes the view back, leaving out defaults (all checks shown, nothing open, page 1) so URLs stay short. */
export function writeAttentionView(view: AttentionView): URLSearchParams {
  const params = writeView({ ...view.filters, page: undefined, view: undefined })
  if (view.checks.length < checkKeys.length) params.set('checks', view.checks.join(','))
  if (view.open.length > 0) params.set('open', view.open.join(','))
  for (const key of checkKeys) {
    const page = view.pages[key]
    if (page !== undefined && page >= 2 && view.open.includes(key)) params.set(`page.${key}`, String(page))
  }
  return params
}

/** The sort the API applies when the URL does not say: newest additions first, even while searching. */
export function effectiveSort(filters: LibraryView): { sort: CopySort; dir: SortDirection } {
  const sort = filters.sort === undefined || filters.sort === 'Relevance' ? 'DateAdded' : filters.sort
  return { sort, dir: filters.dir ?? defaultDirection(sort) }
}

/** The counts request: the filters only. The sort does not change a count, so it stays out of the cache key. */
export function toCountsQuery(filters: LibraryView): FilterQuery {
  return { ...toFilterQuery(filters), sort: undefined, dir: undefined }
}

/** One card's rows request: the filters, the sort, and the card's own page. */
export function toCheckQuery(filters: LibraryView, page: number): AttentionCheckQuery {
  return { ...toFilterQuery({ ...filters, ...effectiveSort(filters) }), page, pageSize: ATTENTION_PAGE_SIZE }
}

export type AttentionCounts = components['schemas']['AttentionCounts']
