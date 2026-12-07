import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { member, problem, signedOut } from '@/test/auth-handlers'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

describe('AcceptInvitePage', () => {
  it('creates the account and opens the library', async () => {
    let body: unknown
    server.use(
      signedOut(),
      http.get('*/api/auth/invitations/:token', () =>
        HttpResponse.json({ email: member.email, role: 'Member' }),
      ),
      http.post('*/api/auth/accept-invite', async ({ request }) => {
        body = await request.json()
        return HttpResponse.json(member)
      }),
    )
    renderRoute('/accept-invite?token=abc123')

    expect(await screen.findByText(member.email)).toBeInTheDocument()
    const user = userEvent.setup()
    await user.type(screen.getByLabelText('Password'), 'my long new password')
    await user.type(screen.getByLabelText('Confirm password'), 'my long new password')
    await user.click(screen.getByRole('button', { name: 'Create account' }))

    expect(await screen.findByRole('heading', { name: 'Library' })).toBeInTheDocument()
    expect(body).toEqual({ token: 'abc123', password: 'my long new password' })
  })

  it('explains why a link cannot be used', async () => {
    server.use(
      signedOut(),
      http.get('*/api/auth/invitations/:token', () =>
        problem(404, { title: 'Invitation not valid.', detail: 'This invitation has expired.' }),
      ),
    )
    renderRoute('/accept-invite?token=old')

    expect(
      await screen.findByText(/This invitation has expired\. Ask the person who invited you/),
    ).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Go to sign in' })).toHaveAttribute('href', '/login')
  })

  it('handles a link without a token', async () => {
    server.use(signedOut())
    renderRoute('/accept-invite')

    expect(await screen.findByText(/The invitation link is incomplete or not valid\./)).toBeInTheDocument()
  })

  it('shows the password policy error from the server next to the field', async () => {
    server.use(
      signedOut(),
      http.get('*/api/auth/invitations/:token', () =>
        HttpResponse.json({ email: member.email, role: 'Member' }),
      ),
      http.post('*/api/auth/accept-invite', () =>
        problem(400, { errors: { password: ['Passwords must be at least 12 characters.'] } }),
      ),
    )
    renderRoute('/accept-invite?token=abc123')

    const user = userEvent.setup()
    await user.type(await screen.findByLabelText('Password'), 'twelve chars')
    await user.type(screen.getByLabelText('Confirm password'), 'twelve chars')
    await user.click(screen.getByRole('button', { name: 'Create account' }))

    expect(await screen.findByText('Passwords must be at least 12 characters.')).toBeInTheDocument()
  })
})
