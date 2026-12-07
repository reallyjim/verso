import { screen } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { member, signedInAs, signedOut } from '@/test/auth-handlers'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

describe('routes', () => {
  it('shows the library inside the app shell when signed in', async () => {
    server.use(signedInAs(member))
    renderRoute('/')

    expect(await screen.findByRole('heading', { name: 'Library' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Account menu' })).toHaveTextContent(member.email)
  })

  it('shows a not-found page with a way back for unknown paths', async () => {
    server.use(signedInAs(member))
    renderRoute('/no/such/page')

    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back to the library' })).toHaveAttribute('href', '/')
  })

  it('sends signed-out visitors to sign in, remembering where they were going', async () => {
    server.use(signedOut())
    const { router } = renderRoute('/books/42?tab=notes')

    expect(await screen.findByRole('heading', { name: 'Sign in to Verso' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/login')
    expect(router.state.location.search).toBe('?returnTo=%2Fbooks%2F42%3Ftab%3Dnotes')
  })

  it('shows an error with a retry button when the server cannot be reached', async () => {
    server.use(http.get('*/api/auth/me', () => HttpResponse.error()))
    renderRoute('/')

    expect(
      await screen.findByText('Verso could not reach the server. Check your connection.'),
    ).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Try again' })).toBeInTheDocument()
  })
})
