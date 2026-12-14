import { http, HttpResponse } from 'msw'
import type { components } from '@/api/generated/schema'

type Me = components['schemas']['MeResponse']

export const member: Me = {
  id: '0193a4d2-0000-7000-8000-000000000001',
  email: 'reader@verso.test',
  roles: ['Member'],
  mustChangePassword: false,
}

export const viewer: Me = {
  id: '0193a4d2-0000-7000-8000-0000000000b1',
  email: 'guest@verso.test',
  roles: ['Viewer'],
  mustChangePassword: false,
}

export const admin: Me = {
  id: '0193a4d2-0000-7000-8000-0000000000a1',
  email: 'admin@verso.test',
  roles: ['Admin'],
  mustChangePassword: false,
}

export function problem(status: number, body: Record<string, unknown>) {
  return HttpResponse.json(
    { status, ...body },
    { status, headers: { 'Content-Type': 'application/problem+json' } },
  )
}

/** GET /api/auth/me answers with this user. */
export const signedInAs = (me: Me) => http.get('*/api/auth/me', () => HttpResponse.json(me))

/** GET /api/auth/me answers 401, as it does when nobody is signed in. */
export const signedOut = () => http.get('*/api/auth/me', () => problem(401, { title: 'Unauthorized' }))
