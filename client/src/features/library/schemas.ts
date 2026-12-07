import { z } from 'zod'
import { conditionLabels, formatLabels, readingStatusLabels } from '@/features/books/labels'
import type { FilterName, LibraryView } from '@/features/library/library-view'

/**
 * The filters form. Like the book form, every value is text as the inputs hold it ("" means "any");
 * `toFilters` converts to the view's types when the form is applied.
 */
const keys = <T extends string>(labels: Record<T, string>) => Object.keys(labels) as [T, ...T[]]
const anyOr = <T extends string>(labels: Record<T, string>) => z.enum(keys(labels)).or(z.literal(''))
const yesNo = z.enum(['', 'yes', 'no'])
const year = z
  .string()
  .trim()
  .refine((value) => value === '' || /^\d{4}$/.test(value), 'Enter a four-digit year.')
const date = z.union([z.literal(''), z.iso.date('Enter a date.')])

export const filterFormSchema = z
  .object({
    author: z.string(),
    tag: z.string(),
    location: z.string(),
    format: anyOr(formatLabels),
    condition: anyOr(conditionLabels),
    readingStatus: anyOr(readingStatusLabels),
    signed: yesNo,
    firstEdition: yesNo,
    rare: yesNo,
    yearFrom: year,
    yearTo: year,
    acquiredFrom: date,
    acquiredTo: date,
  })
  .refine((v) => v.yearFrom === '' || v.yearTo === '' || Number(v.yearFrom) <= Number(v.yearTo), {
    path: ['yearTo'],
    error: 'The end year is before the start year.',
  })
  // ISO dates (yyyy-mm-dd) compare correctly as text.
  .refine((v) => v.acquiredFrom === '' || v.acquiredTo === '' || v.acquiredFrom <= v.acquiredTo, {
    path: ['acquiredTo'],
    error: 'The end date is before the start date.',
  })

export type FilterFormValues = z.infer<typeof filterFormSchema>

const flagValue = (value: boolean | undefined) => (value === undefined ? '' : value ? 'yes' : 'no')
const flagFrom = (value: 'yes' | 'no' | '') => (value === '' ? undefined : value === 'yes')
const orUndefined = <T extends string>(value: T | '') => (value === '' ? undefined : value)

/** The form's starting values: the filters currently in the URL. */
export function toFormValues(view: LibraryView): FilterFormValues {
  return {
    author: view.author ?? '',
    tag: view.tag ?? '',
    location: view.location ?? '',
    format: view.format ?? '',
    condition: view.condition ?? '',
    readingStatus: view.readingStatus ?? '',
    signed: flagValue(view.signed),
    firstEdition: flagValue(view.firstEdition),
    rare: flagValue(view.rare),
    yearFrom: view.yearFrom === undefined ? '' : String(view.yearFrom),
    yearTo: view.yearTo === undefined ? '' : String(view.yearTo),
    acquiredFrom: view.acquiredFrom ?? '',
    acquiredTo: view.acquiredTo ?? '',
  }
}

/**
 * Every filter, each either set or cleared (undefined), ready to merge into the view. `-?` makes every key
 * required, so the compiler complains here if a filter is added to the view but forgotten in the form.
 */
type AllFilters = { [K in FilterName]-?: LibraryView[K] }

export function toFilters(values: FilterFormValues): AllFilters {
  return {
    author: orUndefined(values.author),
    tag: orUndefined(values.tag),
    location: orUndefined(values.location),
    format: orUndefined(values.format),
    condition: orUndefined(values.condition),
    readingStatus: orUndefined(values.readingStatus),
    signed: flagFrom(values.signed),
    firstEdition: flagFrom(values.firstEdition),
    rare: flagFrom(values.rare),
    yearFrom: values.yearFrom === '' ? undefined : Number(values.yearFrom),
    yearTo: values.yearTo === '' ? undefined : Number(values.yearTo),
    acquiredFrom: orUndefined(values.acquiredFrom),
    acquiredTo: orUndefined(values.acquiredTo),
  }
}

/** The same form with nothing chosen. */
export const noFilters: FilterFormValues = toFormValues({})
