import type { components } from '@/api/generated/schema'

type Schemas = components['schemas']
// NonNullable: the OpenAPI document marks these enums nullable where a property is optional.
export type BookFormat = NonNullable<Schemas['BookFormat']>
export type CopyCondition = NonNullable<Schemas['CopyCondition']>
export type ReadingStatus = NonNullable<Schemas['ReadingStatus']>
export type ContributorRole = NonNullable<Schemas['ContributorRole']>
export type EditionSource = Schemas['EditionSource']

// Display names for the API's enum values. `Record<BookFormat, string>` makes the compiler insist on an
// entry for every value, so a value added to the API (and the regenerated client) cannot be forgotten here.
export const formatLabels: Record<BookFormat, string> = {
  Hardcover: 'Hardcover',
  Paperback: 'Paperback',
  MassMarketPaperback: 'Mass-market paperback',
  Ebook: 'E-book',
  Audiobook: 'Audiobook',
}

export const conditionLabels: Record<CopyCondition, string> = {
  New: 'New',
  LikeNew: 'Like new',
  VeryGood: 'Very good',
  Good: 'Good',
  Fair: 'Fair',
  Poor: 'Poor',
}

export const readingStatusLabels: Record<ReadingStatus, string> = {
  Unread: 'Unread',
  Reading: 'Reading',
  Read: 'Read',
  DidNotFinish: 'Did not finish',
}

export const roleLabels: Record<ContributorRole, string> = {
  Author: 'Author',
  Editor: 'Editor',
  Illustrator: 'Illustrator',
  Translator: 'Translator',
}

export const sourceLabels: Record<EditionSource, string> = {
  Manual: 'entered by hand',
  OpenLibrary: 'Open Library',
  GoogleBooks: 'Google Books',
}

export type CoverSource = NonNullable<Schemas['CoverSource']>
export type CoverStatus = Schemas['CoverStatus']

/** Where an edition's cover came from, for the caption on the detail page (docs/SPEC.md 10.6). */
export const coverSourceLabels: Record<CoverSource, string> = {
  OpenLibraryCoverId: 'Open Library',
  OpenLibraryOlid: 'Open Library',
  OpenLibraryIsbn: 'Open Library',
  GoogleBooks: 'Google Books',
  OtherEdition: 'another edition',
  LibraryThing: 'LibraryThing',
}

/** The keys of a label record as a typed array, for building <select> options. */
export function optionsOf<T extends string>(labels: Record<T, string>): { value: T; label: string }[] {
  return (Object.keys(labels) as T[]).map((value) => ({ value, label: labels[value] }))
}

export type CopySort = NonNullable<Schemas['CopySort']>
export type SortDirection = NonNullable<Schemas['SortDirection']>

export const sortLabels: Record<CopySort, string> = {
  Relevance: 'Best match',
  Title: 'Title',
  Author: 'Author',
  Tag: 'Tag',
  PublicationYear: 'Publication year',
  DateAdded: 'Date added',
  DateAcquired: 'Date acquired',
  PageCount: 'Page count',
}
