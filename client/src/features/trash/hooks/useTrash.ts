import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import { useInvalidateBooks } from '@/features/books/hooks/useCopyMutations'
import { trashKeys } from '@/features/trash/hooks/trash-keys'

export const TRASH_PAGE_SIZE = 24

/** One page of the Trash, newest first (GET /api/trash). */
export function useTrashList(page: number) {
  return useQuery({
    queryKey: trashKeys.list(page),
    queryFn: () => unwrap(api.GET('/api/trash', { params: { query: { page, pageSize: TRASH_PAGE_SIZE } } })),
    placeholderData: keepPreviousData,
  })
}

/**
 * Takes a copy out of the Trash (POST /api/trash/{copyId}/restore). Used by the Trash page's Restore button
 * and by the "Undo" on the delete toast. The copy shows up in the library, the Summary, the facets and the
 * rest again, so everything that shows books is invalidated. If the copy is already gone (restored or
 * purged elsewhere) the answer is 404 and the Trash list is refreshed.
 */
export function useRestoreCopy() {
  const invalidate = useInvalidateBooks()
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (copyId: string) =>
      unwrap(api.POST('/api/trash/{copyId}/restore', { params: { path: { copyId } } })),
    onSuccess: invalidate,
    onError: () => queryClient.invalidateQueries({ queryKey: trashKeys.all }),
  })
}

/** Removes one trashed copy for good (DELETE /api/trash/{copyId}). Nothing visible elsewhere changes. */
export function useDeleteCopyForever() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (copyId: string) =>
      unwrap(api.DELETE('/api/trash/{copyId}', { params: { path: { copyId } } })),
    onSettled: () => queryClient.invalidateQueries({ queryKey: trashKeys.all }),
  })
}

/** Removes everything in the Trash for good; resolves to how many copies that was (POST /api/trash/empty). */
export function useEmptyTrash() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => unwrap(api.POST('/api/trash/empty')),
    onSettled: () => queryClient.invalidateQueries({ queryKey: trashKeys.all }),
  })
}
