import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import type { components } from '@/api/generated/schema'
import { coverPollInterval } from '@/features/books/cover-polling'
import { copyKeys, facetKeys, tagKeys } from '@/features/books/hooks/book-keys'
import type { CopyListQuery } from '@/features/library/library-view'

export type Copy = components['schemas']['CopyDto']
export type CopySummary = components['schemas']['CopySummary']

/**
 * One page of the library for a search, filters and sort. The caller derives `query` from the URL
 * (useLibraryView), and the whole query is the cache key, so every view is cached separately and the
 * back button is instant. `placeholderData: keepPreviousData` keeps showing the current results while the
 * next ones load, instead of flashing a loading state on every keystroke or page change.
 */
export function useCopyList(query: CopyListQuery) {
  return useQuery({
    queryKey: copyKeys.list(query),
    queryFn: () => unwrap(api.GET('/api/copies', { params: { query } })),
    placeholderData: keepPreviousData,
    // While a card's cover is still being looked up, ask again every 2 seconds (see cover-polling.ts).
    refetchInterval: (q) =>
      coverPollInterval(
        q.state.data?.items.some((c) => c.coverStatus === 'Pending') ?? false,
        q.state.dataUpdateCount,
      ),
  })
}

/** One copy with its edition, for the detail and edit pages. */
export function useCopy(id: string) {
  return useQuery({
    queryKey: copyKeys.detail(id),
    queryFn: () => unwrap(api.GET('/api/copies/{id}', { params: { path: { id } } })),
    refetchInterval: (q) =>
      coverPollInterval(q.state.data?.edition.coverStatus === 'Pending', q.state.dataUpdateCount),
  })
}

/** The library's tag names, suggested by the tag editor. */
export function useTags() {
  return useQuery({ queryKey: tagKeys.all, queryFn: () => unwrap(api.GET('/api/tags')) })
}

export type Facets = components['schemas']['Facets']

/** Authors, tags, locations and formats in the library, for the filter controls. */
export function useFacets() {
  return useQuery({ queryKey: facetKeys.all, queryFn: () => unwrap(api.GET('/api/facets')) })
}
