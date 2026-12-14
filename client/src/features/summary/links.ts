/**
 * Where a Summary figure leads: the library list with the matching filter in its URL (docs/SPEC.md 12.6).
 * The names are the library page's view parameters (features/library/library-view.ts), so the count there
 * matches the figure here. Built as plain strings: these are ordinary links, not navigation code.
 */
const toLibrary = (params: Record<string, string>) => `/?${new URLSearchParams(params).toString()}`

export const authorLink = (name: string) => toLibrary({ author: name })

export const formatLink = (format: string) => toLibrary({ format })

export const signedLink = () => toLibrary({ signed: 'true' })

/** A decade is its ten years, 1960 to 1969; the "before 1900" bucket is everything up to 1899. */
export const eraLink = (era: { decadeStart: number; isBefore1900: boolean }) =>
  era.isBefore1900
    ? toLibrary({ yearTo: '1899' })
    : toLibrary({ yearFrom: String(era.decadeStart), yearTo: String(era.decadeStart + 9) })

/** "1960s", or "Before 1900". */
export const eraLabel = (era: { decadeStart: number; isBefore1900: boolean }) =>
  era.isBefore1900 ? 'Before 1900' : `${String(era.decadeStart)}s`

export const percent = (part: number, whole: number) => (whole === 0 ? 0 : Math.round((part / whole) * 100))
