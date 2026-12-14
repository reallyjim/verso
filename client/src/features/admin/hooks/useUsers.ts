import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import type { components } from '@/api/generated/schema'
import { userKeys } from '@/features/admin/hooks/admin-keys'

export const ADMIN_PAGE_SIZE = 50

/** One page of users, ordered by email (GET /api/admin/users). */
export function useUserList(page: number) {
  return useQuery({
    queryKey: userKeys.list(page),
    queryFn: () =>
      unwrap(api.GET('/api/admin/users', { params: { query: { page, pageSize: ADMIN_PAGE_SIZE } } })),
    placeholderData: keepPreviousData,
  })
}

/** Disables a user: they cannot sign in, and their sessions end (POST /api/admin/users/{id}/disable). */
export function useDisableUser() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) =>
      unwrap(api.POST('/api/admin/users/{id}/disable', { params: { path: { id } } })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: userKeys.all }),
  })
}

export function useEnableUser() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) =>
      unwrap(api.POST('/api/admin/users/{id}/enable', { params: { path: { id } } })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: userKeys.all }),
  })
}

type UserRole = components['schemas']['UserRole']

/** Gives a user another role (PUT /api/admin/users/{id}/role). It applies on their next request. */
export function useChangeUserRole() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, role }: { id: string; role: UserRole }) =>
      unwrap(api.PUT('/api/admin/users/{id}/role', { params: { path: { id } }, body: { role } })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: userKeys.all }),
  })
}
