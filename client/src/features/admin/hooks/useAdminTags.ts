import { useMutation, useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import { adminTagKeys } from '@/features/admin/hooks/admin-keys'
import { copyKeys, facetKeys, tagKeys } from '@/features/books/hooks/book-keys'

/** Every tag of the library with how many books use it (GET /api/admin/tags). */
export function useAdminTagList() {
  return useQuery({
    queryKey: adminTagKeys.all,
    queryFn: () => unwrap(api.GET('/api/admin/tags')),
  })
}

/**
 * Renaming, merging and deleting a tag changes more than this page's list: books show their tags, the
 * library's tag filter and the tag editor's suggestions read them too. So each mutation marks all of those
 * stale, and TanStack Query refetches the ones on screen.
 */
function invalidateTagData(queryClient: QueryClient) {
  return Promise.all([
    queryClient.invalidateQueries({ queryKey: adminTagKeys.all }),
    queryClient.invalidateQueries({ queryKey: tagKeys.all }),
    queryClient.invalidateQueries({ queryKey: facetKeys.all }),
    queryClient.invalidateQueries({ queryKey: copyKeys.all }),
  ])
}

export function useRenameTag() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, name }: { id: string; name: string }) =>
      unwrap(api.PUT('/api/admin/tags/{id}', { params: { path: { id } }, body: { name } })),
    onSuccess: () => invalidateTagData(queryClient),
  })
}

/** Merges the tag `id` into `targetId`; the first one is deleted. */
export function useMergeTag() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, targetId }: { id: string; targetId: string }) =>
      unwrap(api.POST('/api/admin/tags/{id}/merge', { params: { path: { id } }, body: { targetId } })),
    onSuccess: () => invalidateTagData(queryClient),
  })
}

export function useDeleteTag() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => unwrap(api.DELETE('/api/admin/tags/{id}', { params: { path: { id } } })),
    onSuccess: () => invalidateTagData(queryClient),
  })
}
