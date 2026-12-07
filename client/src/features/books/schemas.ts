import { z } from 'zod'
import type { components } from '@/api/generated/schema'
import { normalizeScan } from '@/features/bulk-add/normalizeScan'
import type { Copy } from '@/features/books/hooks/useCopies'
import {
  conditionLabels,
  formatLabels,
  readingStatusLabels,
  roleLabels,
  type ContributorRole,
  type ReadingStatus,
} from '@/features/books/labels'

type EditionInput = components['schemas']['EditionInput']
type CopyInput = components['schemas']['CopyInput']
type Edition = components['schemas']['EditionDto']

/**
 * The book form: an edition's fields and the user's copy, in one flat form (the API's validation errors
 * use the same flat names, so they land on the right fields).
 *
 * HTML inputs hold text, so numbers, dates and "not chosen" selects are strings here ("" means empty).
 * The schema checks them as text; `toEditionInput`/`toCopyInput` convert to the API's types on submit.
 * The server checks everything again (ISBN check digits, year range, ...): this is for quick feedback.
 */
const keys = <T extends string>(labels: Record<T, string>) => Object.keys(labels) as [T, ...T[]]
const optional = <T extends string>(labels: Record<T, string>) => z.enum(keys(labels)).or(z.literal(''))
const text = (max: number) => z.string().max(max, `Use at most ${String(max)} characters.`)
const wholeNumber = (label: string, min: number, max: number) =>
  z
    .string()
    .trim()
    .refine(
      (value) => value === '' || (/^\d+$/.test(value) && Number(value) >= min && Number(value) <= max),
      `${label} must be a whole number from ${String(min)} to ${String(max)}.`,
    )

export const bookFormSchema = z
  .object({
    // Edition
    title: z.string().trim().min(1, 'Enter the title.').max(500, 'Use at most 500 characters.'),
    subtitle: text(500),
    authors: z.array(z.object({ name: text(200), role: z.enum(keys(roleLabels)) })),
    hasUnknownAuthor: z.boolean(),
    // Optional; when given, checked by the same parser as the lookup and scanner (CLAUDE.md rule 16).
    isbn: z.string().superRefine((value, ctx) => {
      const scan = normalizeScan(value)
      if (!scan.ok && scan.reason !== 'empty') ctx.addIssue({ code: 'custom', message: scan.message })
    }),
    editionStatement: text(200),
    publisher: text(200),
    publicationYear: wholeNumber('The year', 1000, new Date().getFullYear() + 2),
    pageCount: wholeNumber('The page count', 1, 100_000),
    language: text(35),
    description: text(10_000),
    format: optional(formatLabels),
    // Copy
    condition: optional(conditionLabels),
    location: text(200),
    isSigned: z.boolean(),
    signedNotes: text(2_000),
    isFirstEdition: z.boolean(),
    isRareCollectible: z.boolean(),
    tags: z.array(z.string()).max(50, 'Use at most 50 tags.'),
    dateAcquired: z.string(),
    purchasePrice: z
      .string()
      .trim()
      .refine((value) => /^(\d{1,10}(\.\d{1,2})?)?$/.test(value), 'Enter an amount such as 12.50.'),
    purchasePriceCurrency: z
      .string()
      .trim()
      .refine((value) => /^[A-Za-z]{3}$/.test(value), 'Use a three-letter code such as USD.'),
    acquisitionSource: text(200),
    readingStatus: z.enum(keys(readingStatusLabels)),
    personalRating: z.enum(['', '1', '2', '3', '4', '5']),
    personalNotes: text(10_000),
    // The versions the form was loaded from, sent back so the server can spot a newer change (edit, and
    // adding a looked-up edition).
    version: z.number().optional(),
    editionVersion: z.number().optional(),
  })
  .refine((book) => book.hasUnknownAuthor || book.authors.some((a) => a.name.trim() !== ''), {
    path: ['authors'],
    error: 'Add at least one author, or tick "Author unknown".',
    // Zod skips whole-object rules while any field is invalid. This rule only reads the two author fields,
    // so run it whenever those are valid, and both messages appear together.
    when: (payload) =>
      !payload.issues.some(
        (issue) => issue.path?.[0] === 'authors' || issue.path?.[0] === 'hasUnknownAuthor',
      ),
  })

export type BookFormValues = z.infer<typeof bookFormSchema>

/** Every field name, for mapping the server's validation errors onto fields. */
export const bookFormFields = Object.keys(bookFormSchema.shape) as (keyof BookFormValues)[]

export const emptyBook: BookFormValues = {
  title: '',
  subtitle: '',
  authors: [{ name: '', role: 'Author' }],
  hasUnknownAuthor: false,
  isbn: '',
  editionStatement: '',
  publisher: '',
  publicationYear: '',
  pageCount: '',
  language: '',
  description: '',
  format: '',
  condition: '',
  location: '',
  isSigned: false,
  signedNotes: '',
  isFirstEdition: false,
  isRareCollectible: false,
  tags: [],
  dateAcquired: '',
  purchasePrice: '',
  purchasePriceCurrency: 'USD',
  acquisitionSource: '',
  readingStatus: 'Unread',
  personalRating: '',
  personalNotes: '',
}

/** An edition's fields as form values; nulls become "" for the inputs. */
function editionValues(e: Edition) {
  return {
    title: e.title,
    subtitle: e.subtitle ?? '',
    authors: e.authors.length > 0 ? e.authors.map((a) => ({ name: a.name, role: a.role })) : [],
    hasUnknownAuthor: e.hasUnknownAuthor,
    isbn: e.isbn13 ?? '',
    editionStatement: e.editionStatement ?? '',
    publisher: e.publisher ?? '',
    publicationYear: e.publicationYear?.toString() ?? '',
    pageCount: e.pageCount?.toString() ?? '',
    language: e.language ?? '',
    description: e.description ?? '',
    format: e.format ?? '',
    editionVersion: e.version,
  } satisfies Partial<BookFormValues>
}

/** The add form after an ISBN lookup: the edition's data, and a fresh copy. */
export function fromEdition(edition: Edition): BookFormValues {
  return { ...emptyBook, ...editionValues(edition) }
}

/** The edit form starts from the saved copy. */
export function fromCopy(copy: Copy): BookFormValues {
  return {
    ...editionValues(copy.edition),
    condition: copy.condition ?? '',
    location: copy.location ?? '',
    isSigned: copy.isSigned,
    signedNotes: copy.signedNotes ?? '',
    isFirstEdition: copy.isFirstEdition,
    isRareCollectible: copy.isRareCollectible,
    tags: copy.tags,
    dateAcquired: copy.dateAcquired ?? '',
    purchasePrice: copy.purchasePrice?.amount.toFixed(2) ?? '',
    purchasePriceCurrency: copy.purchasePrice?.currency ?? 'USD',
    acquisitionSource: copy.acquisitionSource ?? '',
    readingStatus: copy.readingStatus,
    personalRating: copy.personalRating
      ? (String(copy.personalRating) as BookFormValues['personalRating'])
      : '',
    personalNotes: copy.personalNotes ?? '',
    version: copy.version,
  }
}

const orNull = (value: string) => (value.trim() === '' ? null : value.trim())
const numberOrNull = (value: string) => (value.trim() === '' ? null : Number(value))

export function toEditionInput(values: BookFormValues): EditionInput {
  return {
    title: values.title.trim(),
    subtitle: orNull(values.subtitle),
    authors: values.hasUnknownAuthor
      ? []
      : values.authors
          .filter((a) => a.name.trim() !== '')
          .map((a): { name: string; role: ContributorRole } => ({ name: a.name.trim(), role: a.role })),
    hasUnknownAuthor: values.hasUnknownAuthor,
    isbn: orNull(values.isbn),
    editionStatement: orNull(values.editionStatement),
    publisher: orNull(values.publisher),
    publicationYear: numberOrNull(values.publicationYear),
    pageCount: numberOrNull(values.pageCount),
    language: orNull(values.language),
    description: orNull(values.description),
    format: values.format || null,
  }
}

export function toCopyInput(values: BookFormValues): CopyInput {
  return {
    tags: values.tags,
    readingStatus: values.readingStatus satisfies ReadingStatus,
    isSigned: values.isSigned,
    // Notes only mean something for a signed copy; the server drops them too (docs/SPEC.md 5.3).
    signedNotes: values.isSigned ? orNull(values.signedNotes) : null,
    isFirstEdition: values.isFirstEdition,
    isRareCollectible: values.isRareCollectible,
    condition: values.condition || null,
    location: orNull(values.location),
    dateAcquired: orNull(values.dateAcquired),
    purchasePrice:
      values.purchasePrice.trim() === ''
        ? null
        : {
            amount: Number(values.purchasePrice),
            currency: values.purchasePriceCurrency.trim().toUpperCase(),
          },
    acquisitionSource: orNull(values.acquisitionSource),
    personalRating: numberOrNull(values.personalRating),
    personalNotes: orNull(values.personalNotes),
  }
}

/** True when any edition field differs from how the form started, so an edit only touches the shared edition when needed. */
export function editionChanged(values: BookFormValues, initial: BookFormValues): boolean {
  return JSON.stringify(toEditionInput(values)) !== JSON.stringify(toEditionInput(initial))
}
