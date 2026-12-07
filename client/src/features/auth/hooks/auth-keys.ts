/**
 * Query keys for the auth feature (docs/SPEC.md 12.3). A query key names a piece of server data in the
 * TanStack Query cache, like a cache key in IMemoryCache. Keeping them in one object means every hook
 * and every invalidation uses exactly the same key.
 */
export const authKeys = {
  me: ['auth', 'me'] as const,
  invitation: (token: string) => ['auth', 'invitation', token] as const,
}
