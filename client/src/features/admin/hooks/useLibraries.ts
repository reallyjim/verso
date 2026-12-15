import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import { libraryKeys, userKeys } from '@/features/admin/hooks/admin-keys'

/** Every library with its member count (GET /api/admin/libraries). Few enough to need no paging. */
export function useLibraryList() {
  return useQuery({
    queryKey: libraryKeys.all,
    queryFn: () => unwrap(api.GET('/api/admin/libraries')),
  })
}

export function useCreateLibrary() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (name: string) => unwrap(api.POST('/api/admin/libraries', { body: { name } })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: libraryKeys.all }),
  })
}

/**
 * Renames a library (PUT /api/admin/libraries/{id}). The name appears in the libraries list and in every
 * user's "library" column, so both lists are refetched.
 */
export function useRenameLibrary() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, name }: { id: string; name: string }) =>
      unwrap(api.PUT('/api/admin/libraries/{id}', { params: { path: { id } }, body: { name } })),
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: libraryKeys.all }),
        queryClient.invalidateQueries({ queryKey: userKeys.all }),
      ]),
  })
}

/** Deletes an empty library (DELETE /api/admin/libraries/{id}); the server answers 409 if it is not empty. */
export function useDeleteLibrary() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => unwrap(api.DELETE('/api/admin/libraries/{id}', { params: { path: { id } } })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: libraryKeys.all }),
  })
}

/**
 * Moves a user to another library (PUT /api/admin/users/{id}/library). It applies on their next request.
 * Both lists change: each user's library column, and the member counts.
 */
export function useMoveUser() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, libraryId }: { id: string; libraryId: string }) =>
      unwrap(api.PUT('/api/admin/users/{id}/library', { params: { path: { id } }, body: { libraryId } })),
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: userKeys.all }),
        queryClient.invalidateQueries({ queryKey: libraryKeys.all }),
      ]),
  })
}
