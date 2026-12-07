import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import type { components } from '@/api/generated/schema'
import { copyKeys, tagKeys, type CopyListParams } from '@/features/books/hooks/book-keys'

export type Copy = components['schemas']['CopyDto']
export type CopySummary = components['schemas']['CopySummary']

export const PAGE_SIZE = 24

/**
 * One page of the library. The page number comes from the URL (the caller reads it with useSearchParams),
 * and is part of the query key, so each page is cached separately and the back button is instant.
 * `placeholderData: keepPreviousData` keeps showing the current page while the next one loads, instead of
 * flashing a loading state.
 */
export function useCopyList(params: CopyListParams) {
  return useQuery({
    queryKey: copyKeys.list(params),
    queryFn: () =>
      unwrap(api.GET('/api/copies', { params: { query: { page: params.page, pageSize: PAGE_SIZE } } })),
    placeholderData: keepPreviousData,
  })
}

/** One copy with its edition, for the detail and edit pages. */
export function useCopy(id: string) {
  return useQuery({
    queryKey: copyKeys.detail(id),
    queryFn: () => unwrap(api.GET('/api/copies/{id}', { params: { path: { id } } })),
  })
}

/** The library's tag names, suggested by the tag editor. */
export function useTags() {
  return useQuery({ queryKey: tagKeys.all, queryFn: () => unwrap(api.GET('/api/tags')) })
}
