import { setupServer } from 'msw/node'

/**
 * The mock API used by unit tests. It starts with no handlers; each test adds the responses it needs
 * with server.use(http.get('/api/...', () => HttpResponse.json(...))).
 */
export const server = setupServer()
