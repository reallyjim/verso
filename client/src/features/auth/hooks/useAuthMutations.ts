import { useMutation, useQueryClient, type QueryClient } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import type { components } from '@/api/generated/schema'
import { authKeys } from '@/features/auth/hooks/auth-keys'
import type { Me } from '@/features/auth/hooks/useMe'

type LoginRequest = components['schemas']['LoginRequest']
type ChangePasswordRequest = components['schemas']['ChangePasswordRequest']
type AcceptInviteRequest = components['schemas']['AcceptInviteRequest']

/**
 * A different person may now be signed in, so nothing cached for the previous one may be shown.
 * Clearing the whole cache and then writing ['auth', 'me'] by hand is deliberate: the login, accept-invite
 * and change-password responses *are* the new user, so storing them saves a round trip and means the
 * redirect that follows already sees the right user (no flash of the login page).
 */
function startSession(queryClient: QueryClient, me: Me | null) {
  queryClient.clear()
  queryClient.setQueryData(authKeys.me, me)
}

/** Mutations change data on the server. useMutation gives the form isPending/error state for free. */
export function useLogin() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: LoginRequest) => unwrap(api.POST('/api/auth/login', { body })),
    onSuccess: (me) => {
      startSession(queryClient, me)
    },
  })
}

export function useLogout() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => unwrap(api.POST('/api/auth/logout')),
    onSuccess: () => {
      startSession(queryClient, null)
    },
  })
}

export function useChangePassword() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: ChangePasswordRequest) => unwrap(api.POST('/api/auth/change-password', { body })),
    onSuccess: (me) => {
      // Same user, new claims (mustChangePassword is now false); see startSession for why we write it.
      queryClient.setQueryData(authKeys.me, me)
    },
  })
}

export function useAcceptInvite() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: AcceptInviteRequest) => unwrap(api.POST('/api/auth/accept-invite', { body })),
    onSuccess: (me) => {
      startSession(queryClient, me)
    },
  })
}
