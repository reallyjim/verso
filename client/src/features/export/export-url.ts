import type { operations } from '@/api/generated/schema'
import type { FilterQuery } from '@/features/library/library-view'

/** The query parameters of GET /api/export, straight from the generated client. */
export type ExportQuery = NonNullable<operations['ExportCopies']['parameters']['query']>

/** Export takes the list's filter and sort parameters; the compiler checks they still line up. */
const sameFilters = (query: FilterQuery): ExportQuery => query

/**
 * The address of an export file (docs/SPEC.md 13), for a plain `<a href download>` link.
 *
 * This is the one place the app builds an API URL itself instead of calling the generated client: the
 * browser has to make this request, not our code, so it can save the response as a file the normal way
 * (with its own progress and "Save as"). The parameter names and values are still typed from the generated
 * OpenAPI types, so a change on the server breaks the build here rather than the download.
 */
export function exportUrl(filters: FilterQuery, fileFormat: ExportQuery['fileFormat']): string {
  const query: ExportQuery = { ...sameFilters(filters), fileFormat }
  const params = new URLSearchParams()
  // Object.entries types the values without `undefined`, but a filter that is not set is present as undefined.
  for (const [name, value] of Object.entries(query) as [string, string | number | boolean | undefined][]) {
    if (value !== undefined) params.set(name, String(value))
  }
  return `/api/export?${params.toString()}`
}
