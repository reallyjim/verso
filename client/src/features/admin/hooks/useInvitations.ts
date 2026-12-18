import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import type { components } from '@/api/generated/schema'
import { invitationKeys } from '@/features/admin/hooks/admin-keys'
import { ADMIN_PAGE_SIZE } from '@/features/admin/hooks/useUsers'

type CreateInvitationRequest = components['schemas']['CreateInvitationRequest']

/** One page of invitations, newest first (GET /api/admin/invitations). */
export function useInvitationList(page: number) {
  return useQuery({
    queryKey: invitationKeys.list(page),
    queryFn: () =>
      unwrap(api.GET('/api/admin/invitations', { params: { query: { page, pageSize: ADMIN_PAGE_SIZE } } })),
    placeholderData: keepPreviousData,
  })
}

/**
 * Creates an invitation. The answer carries the invite link, which the server shows only this once; the
 * page keeps it in component state to display it (it is not cached server data).
 */
export function useCreateInvitation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: CreateInvitationRequest) => unwrap(api.POST('/api/admin/invitations', { body })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: invitationKeys.all }),
  })
}

/**
 * Sends someone a fresh invitation (POST /api/admin/invitations/{id}/reinvite): same address, role and
 * library; the old link stops working. Like a new invitation, the answer carries the one-time link.
 */
export function useReinviteUser() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) =>
      unwrap(api.POST('/api/admin/invitations/{id}/reinvite', { params: { path: { id } } })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: invitationKeys.all }),
  })
}

export function useRevokeInvitation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) =>
      unwrap(api.DELETE('/api/admin/invitations/{id}', { params: { path: { id } } })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: invitationKeys.all }),
  })
}
