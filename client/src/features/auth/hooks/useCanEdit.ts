import { useMe } from '@/features/auth/hooks/useMe'

/**
 * Whether the signed-in user may change data: Members and Admins can, Viewers cannot (docs/SPEC.md 7).
 * Screens use it to hide or skip controls that would only end in a 403. That is a courtesy; the API
 * enforces the rule on every request.
 *
 * This is derived from the `useMe` query on every render rather than copied into state, so a role
 * change shows up as soon as that query is refreshed.
 */
export function useCanEdit(): boolean {
  const roles = useMe().data?.roles ?? []
  return roles.includes('Member') || roles.includes('Admin')
}
