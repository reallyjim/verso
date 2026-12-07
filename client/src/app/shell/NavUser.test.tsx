import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { member, signedInAs } from '@/test/auth-handlers'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

describe('NavUser', () => {
  it('logs out from the account menu and shows the sign-in page', async () => {
    let loggedOut = false
    server.use(
      signedInAs(member),
      http.post('*/api/auth/logout', () => {
        loggedOut = true
        return new HttpResponse(null, { status: 204 })
      }),
    )
    const { router } = renderRoute('/')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Account menu' }))
    await user.click(await screen.findByRole('menuitem', { name: 'Log out' }))

    expect(await screen.findByRole('heading', { name: 'Sign in to Verso' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/login')
    expect(router.state.location.search).toBe('')
    expect(loggedOut).toBe(true)
  })

  it('links to the change-password page', async () => {
    server.use(signedInAs(member))
    renderRoute('/')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Account menu' }))

    expect(await screen.findByRole('menuitem', { name: 'Change password' })).toHaveAttribute(
      'href',
      '/change-password',
    )
  })
})
