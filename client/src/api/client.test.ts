import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { api } from '@/api/client'
import { server } from '@/test/msw-server'

describe('api client', () => {
  it('sends the anti-forgery cookie as a header on state-changing requests', async () => {
    let header: string | null = null
    server.use(
      http.post('/api/auth/logout', ({ request }) => {
        header = request.headers.get('X-XSRF-TOKEN')
        return new HttpResponse(null, { status: 204 })
      }),
    )

    await api.POST('/api/auth/logout')

    expect(header).toBe('test-xsrf-token')
  })

  it('after a 401, fetches a fresh anti-forgery token before the next state-changing request', async () => {
    // The old token belongs to the expired session; the server would reject it on sign-in.
    let header: string | null = null
    server.use(
      http.get('/api/auth/me', () => HttpResponse.json({ title: 'Unauthorized' }, { status: 401 })),
      http.post('/api/auth/login', ({ request }) => {
        header = request.headers.get('X-XSRF-TOKEN')
        return new HttpResponse(null, { status: 204 })
      }),
    )

    await api.GET('/api/auth/me')
    await api.POST('/api/auth/login', { body: { email: 'a@b.test', password: 'whatever-password' } })

    expect(header).toBe('fresh-xsrf-token')
  })
})
