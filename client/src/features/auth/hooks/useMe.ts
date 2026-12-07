import { useQuery } from '@tanstack/react-query'
import { api, ApiError } from '@/api/client'
import type { components } from '@/api/generated/schema'
import { authKeys } from '@/features/auth/hooks/auth-keys'

export type Me = components['schemas']['MeResponse']

/** The signed-in user, or null when nobody is signed in (the API answered 401). */
async function fetchMe(): Promise<Me | null> {
  const { data, error, response } = await api.GET('/api/auth/me')
  if (response.status === 401) return null
  if (!data) throw new ApiError(response.status, error)
  return data
}

/**
 * Who is signed in. This query *is* the app's auth state (docs/SPEC.md 12.3): there is no separate
 * "isLoggedIn" variable. Components that need it call this hook; TanStack Query fetches once and shares
 * the result with every caller.
 *
 * A custom hook is just a function whose name starts with "use" and that calls other hooks. It is how
 * React code shares logic, the way you would extract a service method in C#.
 */
export function useMe() {
  return useQuery({ queryKey: authKeys.me, queryFn: fetchMe, staleTime: 5 * 60_000 })
}
