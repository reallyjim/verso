import { http, HttpResponse } from 'msw'
import { setupServer } from 'msw/node'

/**
 * The mock API used by unit tests. Each test adds the responses it needs with
 * server.use(http.get('/api/...', () => HttpResponse.json(...))).
 *
 * Standing handlers, which a test's own server.use(...) overrides:
 * - an anti-forgery token, as the real API issues: the client asks for one when it has none (for example
 *   after a 401 made it drop the old session's token);
 * - an empty library and no tags, so tests that merely land on the library page need no setup;
 * - the footer's attribution, with no Google Books.
 */
export const server = setupServer(
  http.get('/api/auth/antiforgery', () => {
    document.cookie = 'XSRF-TOKEN=fresh-xsrf-token; path=/'
    return new HttpResponse(null, { status: 204 })
  }),
  http.get('*/api/copies', () => HttpResponse.json({ items: [], total: 0, page: 1, pageSize: 24 })),
  http.get('*/api/tags', () => HttpResponse.json([])),
  http.get('*/api/about', () => HttpResponse.json({ googleBooksEnabled: false })),
)
