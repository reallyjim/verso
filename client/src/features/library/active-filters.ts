import { conditionLabels, formatLabels, readingStatusLabels } from '@/features/books/labels'
import type { LibraryView } from '@/features/library/library-view'

export interface Chip {
  label: string
  /** What to set in the view to remove this filter. */
  clear: Partial<LibraryView>
}

const yesNo = (value: boolean | undefined, yes: string, no: string) =>
  value === undefined ? null : value ? yes : no

function range(from: string | number | undefined, to: string | number | undefined): string | null {
  if (from !== undefined && to !== undefined) return `${String(from)} to ${String(to)}`
  if (from !== undefined) return `from ${String(from)}`
  if (to !== undefined) return `up to ${String(to)}`
  return null
}

/** Each active filter as a short label, with what removes it. A range is one chip. */
export function chipsFor(view: LibraryView): Chip[] {
  const chips: (Chip | null)[] = [
    view.author ? { label: `Author: ${view.author}`, clear: { author: undefined } } : null,
    view.tag ? { label: `Tag: ${view.tag}`, clear: { tag: undefined } } : null,
    view.format ? { label: formatLabels[view.format], clear: { format: undefined } } : null,
    view.condition
      ? { label: `Condition: ${conditionLabels[view.condition]}`, clear: { condition: undefined } }
      : null,
    view.readingStatus
      ? { label: readingStatusLabels[view.readingStatus], clear: { readingStatus: undefined } }
      : null,
    chip(yesNo(view.signed, 'Signed', 'Not signed'), { signed: undefined }),
    chip(yesNo(view.firstEdition, 'First edition', 'Not a first edition'), { firstEdition: undefined }),
    chip(yesNo(view.rare, 'Rare', 'Not rare'), { rare: undefined }),
    view.location ? { label: `Location: ${view.location}`, clear: { location: undefined } } : null,
    chip(prefixed('Published', range(view.yearFrom, view.yearTo)), {
      yearFrom: undefined,
      yearTo: undefined,
    }),
    chip(prefixed('Acquired', range(view.acquiredFrom, view.acquiredTo)), {
      acquiredFrom: undefined,
      acquiredTo: undefined,
    }),
  ]
  return chips.filter((c): c is Chip => c !== null)
}

function chip(label: string | null, clear: Partial<LibraryView>): Chip | null {
  return label === null ? null : { label, clear }
}

function prefixed(prefix: string, text: string | null) {
  return text === null ? null : `${prefix} ${text}`
}
