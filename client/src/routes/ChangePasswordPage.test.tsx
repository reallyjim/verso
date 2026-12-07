import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { member, problem, signedInAs } from '@/test/auth-handlers'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

const bootstrapAdmin = {
  ...member,
  email: 'admin@verso.test',
  roles: ['Admin' as const],
  mustChangePassword: true,
}

async function changePassword(current: string, next: string, confirm = next) {
  const user = userEvent.setup()
  await user.type(await screen.findByLabelText('Current password'), current)
  await user.type(screen.getByLabelText('New password'), next)
  await user.type(screen.getByLabelText('Confirm new password'), confirm)
  await user.click(screen.getByRole('button', { name: 'Change password' }))
}

describe('ChangePasswordPage', () => {
  it('is required before anything else when the password must be changed', async () => {
    server.use(
      signedInAs(bootstrapAdmin),
      http.post('*/api/auth/change-password', () =>
        HttpResponse.json({ ...bootstrapAdmin, mustChangePassword: false }),
      ),
    )
    const { router } = renderRoute('/')

    expect(await screen.findByRole('heading', { name: 'Choose a new password' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/change-password')
    expect(screen.queryByRole('link', { name: 'Cancel' })).not.toBeInTheDocument()

    await changePassword('initial-password-123', 'my own long password')

    expect(await screen.findByRole('heading', { name: 'Library' })).toBeInTheDocument()
  })

  it('checks that the new passwords match and are long enough', async () => {
    server.use(signedInAs(member))
    renderRoute('/change-password')

    await changePassword('current password', 'short', 'different')

    expect(await screen.findByText('Use at least 12 characters.')).toBeInTheDocument()
    expect(screen.getByText('The passwords do not match.')).toBeInTheDocument()
  })

  it('shows a wrong current password next to that field', async () => {
    server.use(
      signedInAs(member),
      http.post('*/api/auth/change-password', () =>
        problem(400, { errors: { currentPassword: ['The current password is incorrect.'] } }),
      ),
    )
    renderRoute('/change-password')

    await changePassword('not my password', 'a brand new password')

    expect(await screen.findByText('The current password is incorrect.')).toBeInTheDocument()
    expect(screen.getByLabelText('Current password')).toHaveAttribute('aria-invalid', 'true')
  })

  it('sends the user to sign in when the session has expired, and back here afterwards', async () => {
    server.use(
      signedInAs(member),
      http.post('*/api/auth/change-password', () => problem(401, { title: 'Unauthorized' })),
    )
    const { router } = renderRoute('/change-password')

    await changePassword('current password', 'a brand new password')

    expect(await screen.findByRole('heading', { name: 'Sign in to Verso' })).toBeInTheDocument()
    expect(router.state.location.search).toBe('?returnTo=%2Fchange-password')
  })
})
