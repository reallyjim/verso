import createClient, { type Middleware } from 'openapi-fetch'
import type { components, paths } from '@/api/generated/schema'

/**
 * The one place that talks HTTP to the API. Every call goes through `api`, which is typed from the
 * generated OpenAPI schema: a wrong path, a missing field or a misspelt property is a compile error.
 *
 *   const { data } = await api.GET('/api/auth/me')
 *
 * Two cross-cutting jobs live here so no feature has to remember them:
 * - anti-forgery: copy the XSRF-TOKEN cookie into the X-XSRF-TOKEN header on state-changing requests;
 * - 401 handling: forget the old session's anti-forgery token, and tell the app the session is gone,
 *   so it can show the login page.
 */

export type ProblemDetails = components['schemas']['HttpValidationProblemDetails']

/** Thrown for any non-2xx response, carrying the RFC 7807 problem details the API sent. */
export class ApiError extends Error {
  readonly status: number
  readonly problem: ProblemDetails

  constructor(status: number, problem: ProblemDetails | undefined) {
    super(problem?.detail ?? problem?.title ?? `Request failed with status ${String(status)}`)
    this.name = 'ApiError'
    this.status = status
    this.problem = problem ?? {}
  }
}

const ANTIFORGERY_COOKIE = 'XSRF-TOKEN'
const ANTIFORGERY_HEADER = 'X-XSRF-TOKEN'
const SAFE_METHODS = new Set(['GET', 'HEAD', 'OPTIONS'])

// A 401 from these means "wrong password" or "not signed in yet", not "your session expired".
const PATHS_WHERE_401_IS_EXPECTED = ['/api/auth/login', '/api/auth/me']

function readCookie(name: string): string | null {
  const entry = document.cookie.split('; ').find((part) => part.startsWith(`${name}=`))
  return entry ? decodeURIComponent(entry.slice(name.length + 1)) : null
}

let onUnauthorized: () => void = () => undefined

/** Called once by the app at startup; see app/App.tsx. */
export function setUnauthorizedHandler(handler: () => void): void {
  onUnauthorized = handler
}

// `window.location.origin` keeps every request on the page's own origin (relative /api URLs), and gives
// tests running in jsdom an absolute URL to resolve against. `fetch` is looked up on every call rather
// than captured once, so the test mock (MSW), which replaces fetch after this module loads, sees requests.
export const api = createClient<paths>({
  baseUrl: window.location.origin,
  credentials: 'same-origin',
  fetch: (request) => globalThis.fetch(request),
})

const antiforgery: Middleware = {
  async onRequest({ request }) {
    if (SAFE_METHODS.has(request.method)) return request
    if (readCookie(ANTIFORGERY_COOKIE) === null) {
      // First state-changing request of this visit: ask the API to issue the token cookie.
      await api.GET('/api/auth/antiforgery')
    }
    request.headers.set(ANTIFORGERY_HEADER, readCookie(ANTIFORGERY_COOKIE) ?? '')
    return request
  },
}

const sessionExpiry: Middleware = {
  onResponse({ request, response }) {
    if (response.status !== 401) return response
    // Anti-forgery tokens are bound to the signed-in user. A 401 means there is no user any more, so a
    // token we still hold belongs to the old session and the server would reject it on the next sign-in.
    // Drop it; the next state-changing request asks for a fresh one (see `antiforgery` above).
    document.cookie = `${ANTIFORGERY_COOKIE}=; Path=/; Max-Age=0; SameSite=Strict`
    if (!PATHS_WHERE_401_IS_EXPECTED.includes(new URL(request.url).pathname)) {
      onUnauthorized()
    }
    return response
  },
}

api.use(antiforgery, sessionExpiry)

/**
 * Turns an openapi-fetch result into "data or throw", which is what TanStack Query expects from a
 * queryFn or mutationFn: a thrown error puts the query or mutation into its error state.
 */
export async function unwrap<T>(
  request: Promise<{ data?: T; error?: unknown; response: Response }>,
): Promise<T> {
  const { data, error, response } = await request
  if (!response.ok) {
    throw new ApiError(response.status, error as ProblemDetails | undefined)
  }
  // For 204 No Content the generated type of `data` is already `undefined`/`never`, so this is sound.
  return data as T
}
