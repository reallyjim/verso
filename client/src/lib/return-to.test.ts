import { describe, expect, it } from 'vitest'
import { loginPath, safeReturnTo } from '@/lib/return-to'

describe('safeReturnTo', () => {
  it.each([
    ['/books/123?tab=notes', '/books/123?tab=notes'],
    ['/', '/'],
  ])('keeps local path %s', (input, expected) => {
    expect(safeReturnTo(input)).toBe(expected)
  })

  it.each([null, '', 'https://evil.example', '//evil.example', '/\\evil.example', 'javascript:alert(1)'])(
    'falls back to / for %s',
    (input) => {
      expect(safeReturnTo(input)).toBe('/')
    },
  )
})

describe('loginPath', () => {
  it('omits returnTo for the home page and encodes it otherwise', () => {
    expect(loginPath('/')).toBe('/login')
    expect(loginPath('/books/1?x=1')).toBe('/login?returnTo=%2Fbooks%2F1%3Fx%3D1')
  })
})
