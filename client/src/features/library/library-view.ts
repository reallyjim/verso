import { z } from 'zod'
import type { operations } from '@/api/generated/schema'
import {
  conditionLabels,
  formatLabels,
  readingStatusLabels,
  sortLabels,
  type CopySort,
  type SortDirection,
} from '@/features/books/labels'

/** The query parameters of GET /api/copies, straight from the generated client. */
export type CopyListQuery = NonNullable<operations['ListCopies']['parameters']['query']>

export const PAGE_SIZE = 24

/**
 * The library page's view state (docs/SPEC.md 9): search, filters, sort, page and grid/list, all kept in the
 * URL's query string, so reload, bookmarks, shared links and the back button reproduce the view.
 *
 * The URL is user-editable text, so it is parsed with a Zod schema. `.catch(undefined)` on every field
 * means a broken or outdated value ("?format=Scroll", "?page=abc") is simply ignored rather than shown as
 * an error: the page falls back to the default for that field. Parameter names match the API's, so most
 * values pass straight through to the request.
 */
const keys = <T extends string>(labels: Record<T, string>) => Object.keys(labels) as [T, ...T[]]
const text = z.string().trim().min(1).max(200).optional().catch(undefined)
const choice = <T extends string>(labels: Record<T, string>) =>
  z.enum(keys(labels)).optional().catch(undefined)
const flag = z
  .enum(['true', 'false'])
  .transform((value) => value === 'true')
  .optional()
  .catch(undefined)
const year = z.coerce.number().int().min(1000).max(9999).optional().catch(undefined)
const date = z.iso.date().optional().catch(undefined)

const libraryViewSchema = z.object({
  q: text,
  author: text,
  tag: text,
  format: choice(formatLabels),
  condition: choice(conditionLabels),
  readingStatus: choice(readingStatusLabels),
  signed: flag,
  firstEdition: flag,
  rare: flag,
  location: text,
  yearFrom: year,
  yearTo: year,
  acquiredFrom: date,
  acquiredTo: date,
  sort: choice(sortLabels),
  dir: z.enum(['Asc', 'Desc']).optional().catch(undefined),
  page: z.coerce.number().int().min(2).optional().catch(undefined),
  view: z.enum(['grid', 'list']).optional().catch(undefined),
})

export type LibraryView = z.output<typeof libraryViewSchema>

/** The filters (everything that narrows the list except the search text), in the order chips show them. */
export const filterNames = [
  'author',
  'tag',
  'format',
  'condition',
  'readingStatus',
  'signed',
  'firstEdition',
  'rare',
  'location',
  'yearFrom',
  'yearTo',
  'acquiredFrom',
  'acquiredTo',
] as const satisfies readonly (keyof LibraryView)[]

export type FilterName = (typeof filterNames)[number]

/** Reads the view from the URL's query string. Unknown parameters are dropped; bad values become defaults. */
export function readView(searchParams: URLSearchParams): LibraryView {
  const view = libraryViewSchema.parse(Object.fromEntries(searchParams))
  // An inverted range would only produce an error from the API; ignore its end instead.
  if (view.yearFrom !== undefined && view.yearTo !== undefined && view.yearFrom > view.yearTo)
    view.yearTo = undefined
  if (view.acquiredFrom && view.acquiredTo && view.acquiredFrom > view.acquiredTo) view.acquiredTo = undefined
  return view
}

/**
 * Writes the view back as a query string, leaving out defaults so URLs stay short. Parameters always come
 * in the schema's order, so one view always has one URL (and one browser history entry looks like another).
 */
export function writeView(view: LibraryView): URLSearchParams {
  const params = new URLSearchParams()
  for (const name of Object.keys(libraryViewSchema.shape) as (keyof LibraryView)[]) {
    const value = view[name]
    if (value === undefined || (name === 'view' && value === 'grid')) continue
    params.set(name, String(value))
  }
  return params
}

/** True when a search or any filter narrows the list, so "no books" means "no matches", not "empty library". */
export function isNarrowed(view: LibraryView): boolean {
  return view.q !== undefined || filterNames.some((name) => view[name] !== undefined)
}

/**
 * The sort the API applies when the URL does not say: best match while searching, otherwise newest first;
 * text sorts read A to Z, numbers and dates largest or newest first. Mirrors ListCopies on the server, so the
 * sort control can show what the list is actually sorted by.
 */
export function effectiveSort(view: LibraryView): { sort: CopySort; dir: SortDirection } {
  const sort =
    view.sort === undefined || view.sort === 'Relevance' ? (view.q ? 'Relevance' : 'DateAdded') : view.sort
  return { sort, dir: view.dir ?? defaultDirection(sort) }
}

export function defaultDirection(sort: CopySort): SortDirection {
  return sort === 'Title' || sort === 'Author' || sort === 'Tag' ? 'Asc' : 'Desc'
}

/** The view's filters and sort, as API query parameters: what the list and the export have in common. */
export function toFilterQuery(view: LibraryView): FilterQuery {
  const { q, author, tag, format, condition, readingStatus, signed, firstEdition, rare, location } = view
  const { yearFrom, yearTo, acquiredFrom, acquiredTo, sort, dir } = view
  return {
    ...{ q, author, tag, format, condition, readingStatus, signed, firstEdition, rare, location },
    ...{ yearFrom, yearTo, acquiredFrom, acquiredTo, sort, dir },
  }
}

export type FilterQuery = Omit<CopyListQuery, 'page' | 'pageSize'>

/** The API request for a view: everything but the grid/list choice, which only changes how results look. */
export function toListQuery(view: LibraryView): CopyListQuery {
  return { ...toFilterQuery(view), page: view.page ?? 1, pageSize: PAGE_SIZE }
}
