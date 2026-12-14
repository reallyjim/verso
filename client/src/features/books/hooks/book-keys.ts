import type { CopyListQuery } from '@/features/library/library-view'

/**
 * Query keys for books (docs/SPEC.md 12.3). Keys are arrays that nest like folders: invalidating
 * ['copies'] marks every list *and* every detail as stale; invalidating ['copies', 'list'] only the lists.
 * A list's key holds the whole request (search, filters, sort, page), so each combination is cached on its own.
 */

export const copyKeys = {
  all: ['copies'] as const,
  lists: () => ['copies', 'list'] as const,
  list: (query: CopyListQuery) => ['copies', 'list', query] as const,
  detail: (id: string) => ['copies', 'detail', id] as const,
}

export const tagKeys = {
  all: ['tags'] as const,
}

/** The filter choices for the library page (GET /api/facets). Any change to books can change them. */
export const facetKeys = {
  all: ['facets'] as const,
}

/** The Summary page's one request (GET /api/summary). Any change to copies or editions can change it. */
export const summaryKeys = {
  all: ['summary'] as const,
}
