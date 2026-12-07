import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import type { components } from '@/api/generated/schema'
import { copyKeys, facetKeys, tagKeys } from '@/features/books/hooks/book-keys'
import { lookupKeys } from '@/features/lookup/hooks/lookup-keys'

type CreateCopyCommand = components['schemas']['CreateCopyCommand']
type UpdateCopyCommand = components['schemas']['UpdateCopyCommand']

/**
 * After a change, mark the affected cached data as stale instead of editing the cache by hand
 * (docs/SPEC.md 12.3). TanStack Query refetches whatever is on screen; everything else is refetched
 * the next time it is shown. Tags and the filter choices (facets) are included because saving a copy can create new ones, and ISBN
 * lookups because they show how many copies you own and the edition's details.
 */
function useInvalidateBooks() {
  const queryClient = useQueryClient()
  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: copyKeys.all }),
      queryClient.invalidateQueries({ queryKey: tagKeys.all }),
      queryClient.invalidateQueries({ queryKey: facetKeys.all }),
      queryClient.invalidateQueries({ queryKey: lookupKeys.all }),
    ])
}

export function useCreateCopy() {
  const invalidate = useInvalidateBooks()
  return useMutation({
    mutationFn: (body: CreateCopyCommand) => unwrap(api.POST('/api/copies', { body })),
    onSuccess: invalidate,
  })
}

export function useUpdateCopy(id: string) {
  const invalidate = useInvalidateBooks()
  return useMutation({
    mutationFn: (body: UpdateCopyCommand) =>
      unwrap(api.PUT('/api/copies/{id}', { params: { path: { id } }, body })),
    onSuccess: invalidate,
  })
}

export function useDeleteCopy(id: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => unwrap(api.DELETE('/api/copies/{id}', { params: { path: { id } } })),
    onSuccess: async () => {
      // The copy is gone, so drop its cached detail rather than refetch it (that would only answer 404).
      queryClient.removeQueries({ queryKey: copyKeys.detail(id) })
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: copyKeys.lists() }),
        queryClient.invalidateQueries({ queryKey: tagKeys.all }),
        queryClient.invalidateQueries({ queryKey: facetKeys.all }),
        queryClient.invalidateQueries({ queryKey: lookupKeys.all }),
      ])
    },
  })
}
