import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import type { components } from '@/api/generated/schema'
import { copyKeys, facetKeys, summaryKeys, tagKeys } from '@/features/books/hooks/book-keys'
import { attentionKeys } from '@/features/attention/hooks/attention-keys'
import { trashKeys } from '@/features/trash/hooks/trash-keys'
import { lookupKeys } from '@/features/lookup/hooks/lookup-keys'

type CreateCopyCommand = components['schemas']['CreateCopyCommand']
type UpdateCopyCommand = components['schemas']['UpdateCopyCommand']
type CreateCopiesBatchCommand = components['schemas']['CreateCopiesBatchCommand']
type EditionInput = components['schemas']['EditionInput']

/**
 * After a change, mark the affected cached data as stale instead of editing the cache by hand
 * (docs/SPEC.md 12.3). TanStack Query refetches whatever is on screen; everything else is refetched
 * the next time it is shown. Tags and the filter choices (facets) are included because saving a copy can create new ones, and ISBN
 * lookups because they show how many copies you own and the edition's details.
 */
export function useInvalidateBooks() {
  const queryClient = useQueryClient()
  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: copyKeys.all }),
      queryClient.invalidateQueries({ queryKey: tagKeys.all }),
      queryClient.invalidateQueries({ queryKey: facetKeys.all }),
      queryClient.invalidateQueries({ queryKey: summaryKeys.all }),
      queryClient.invalidateQueries({ queryKey: lookupKeys.all }),
      queryClient.invalidateQueries({ queryKey: trashKeys.all }),
      queryClient.invalidateQueries({ queryKey: attentionKeys.all }),
    ])
}

export function useCreateCopy() {
  const invalidate = useInvalidateBooks()
  return useMutation({
    mutationFn: (body: CreateCopyCommand) => unwrap(api.POST('/api/copies', { body })),
    onSuccess: invalidate,
  })
}

/**
 * Saves a bulk-add session (POST /api/copies/batch). The answer reports each item, saved or not; the page
 * uses it to update the queue. Everything that shows books is invalidated, as for a single add.
 */
export function useCreateCopiesBatch() {
  const invalidate = useInvalidateBooks()
  return useMutation({
    mutationFn: (body: CreateCopiesBatchCommand) => unwrap(api.POST('/api/copies/batch', { body })),
    onSuccess: invalidate,
  })
}

/**
 * Adds an edition to the catalog by hand, without a copy (bulk add's "Enter manually": the copy is created
 * later, with the session). Lookups are invalidated, so the ISBN's lookup now finds the new edition.
 */
export function useCreateEdition() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: EditionInput) => unwrap(api.POST('/api/editions', { body })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: lookupKeys.all }),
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
        queryClient.invalidateQueries({ queryKey: summaryKeys.all }),
        queryClient.invalidateQueries({ queryKey: lookupKeys.all }),
        // The copy is now in the Trash.
        queryClient.invalidateQueries({ queryKey: trashKeys.all }),
        queryClient.invalidateQueries({ queryKey: attentionKeys.all }),
      ])
    },
  })
}
