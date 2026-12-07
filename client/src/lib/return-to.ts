/**
 * The page to go back to after signing in, from the ?returnTo= query parameter. Only paths on this site
 * are allowed: anything else (https://evil.example, //evil.example, /\evil.example) falls back to "/",
 * so a crafted login link cannot send the user to another site.
 */
export function safeReturnTo(value: string | null): string {
  if (!value?.startsWith('/') || value.startsWith('//') || value.startsWith('/\\')) return '/'
  return value
}

/** The login URL that brings the user back to `path` afterwards. */
export function loginPath(path: string): string {
  return path === '/' ? '/login' : `/login?returnTo=${encodeURIComponent(path)}`
}
