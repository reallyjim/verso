import type { QueryClient } from '@tanstack/react-query'
import { setUnauthorizedHandler } from '@/api/client'
import { authKeys } from '@/features/auth/hooks/auth-keys'

/**
 * When any request answers 401 (the session expired or was ended elsewhere), mark the user as signed
 * out. Writing ['auth', 'me'] directly is deliberate: the server has just told us the answer, and
 * RequireAuth reacts to it at once by sending the user to /login with a returnTo (acceptance criterion 13).
 */
export function connectSessionExpiry(queryClient: QueryClient): void {
  setUnauthorizedHandler(() => {
    queryClient.setQueryData(authKeys.me, null)
  })
}
