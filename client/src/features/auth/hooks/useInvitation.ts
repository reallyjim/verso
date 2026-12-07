import { useQuery } from '@tanstack/react-query'
import { api, unwrap } from '@/api/client'
import { authKeys } from '@/features/auth/hooks/auth-keys'

/** Checks an invitation token from the link. Errors (expired, used, revoked) are shown, not retried. */
export function useInvitation(token: string) {
  return useQuery({
    queryKey: authKeys.invitation(token),
    queryFn: () => unwrap(api.GET('/api/auth/invitations/{token}', { params: { path: { token } } })),
    enabled: token.length > 0,
    retry: false,
  })
}
