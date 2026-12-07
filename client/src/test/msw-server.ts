import { http, HttpResponse } from 'msw'
import { setupServer } from 'msw/node'

/**
 * The mock API used by unit tests. Each test adds the responses it needs with
 * server.use(http.get('/api/...', () => HttpResponse.json(...))).
 *
 * The one standing handler issues an anti-forgery token, as the real API does: the API client asks for
 * one when it has none (for example after a 401 made it drop the old session's token).
 */
export const server = setupServer(
  http.get('/api/auth/antiforgery', () => {
    document.cookie = 'XSRF-TOKEN=fresh-xsrf-token; path=/'
    return new HttpResponse(null, { status: 204 })
  }),
)
