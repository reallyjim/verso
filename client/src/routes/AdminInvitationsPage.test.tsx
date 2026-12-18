import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { components } from '@/api/generated/schema'
import { admin, problem, signedInAs } from '@/test/auth-handlers'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

type InvitationSummary = components['schemas']['InvitationSummary']
type CreatedInvitation = components['schemas']['CreatedInvitation']

const pending: InvitationSummary = {
  id: '0193a4d2-0000-7000-8000-00000000b001',
  email: 'friend@verso.test',
  role: 'Member',
  status: 'Pending',
  createdAt: '2026-12-01T10:00:00Z',
  expiresAt: '2026-12-08T10:00:00Z',
}
const accepted: InvitationSummary = {
  ...pending,
  id: '0193a4d2-0000-7000-8000-00000000b002',
  email: 'joined@verso.test',
  status: 'Accepted',
}

const list = (items: InvitationSummary[]) =>
  http.get('*/api/admin/invitations', () =>
    HttpResponse.json({ items, total: items.length, page: 1, pageSize: 50 }),
  )

describe('AdminInvitationsPage', () => {
  it('creates an invitation and shows its link once', async () => {
    const created: InvitationSummary = {
      ...pending,
      id: '0193a4d2-0000-7000-8000-00000000b003',
      email: 'new@verso.test',
    }
    let body: unknown
    server.use(
      signedInAs(admin),
      list([]),
      http.post('*/api/admin/invitations', async ({ request }) => {
        body = await request.json()
        const response: CreatedInvitation = {
          invitation: created,
          link: 'http://localhost:8080/accept-invite?token=abc123',
        }
        return HttpResponse.json(response, { status: 201 })
      }),
    )
    renderRoute('/admin/invitations')
    const user = userEvent.setup()

    expect(await screen.findByText('No invitations yet.')).toBeInTheDocument()
    await user.type(screen.getByLabelText('Email address'), 'new@verso.test')
    expect(
      within(screen.getByLabelText('Role'))
        .getAllByRole('option')
        .map((o) => o.textContent),
    ).toEqual(['Viewer', 'Member', 'Admin'])
    await user.selectOptions(screen.getByLabelText('Role'), 'Admin')
    await user.click(screen.getByRole('button', { name: 'Create invitation' }))

    expect(await screen.findByText('Invitation for new@verso.test created')).toBeInTheDocument()
    expect(screen.getByLabelText('Invitation link')).toHaveValue(
      'http://localhost:8080/accept-invite?token=abc123',
    )
    expect(body).toEqual({ email: 'new@verso.test', role: 'Admin' })
    expect(screen.getByLabelText('Email address')).toHaveValue('') // ready for the next one
  })

  it('checks the email address before sending, and shows the server’s field errors', async () => {
    server.use(
      signedInAs(admin),
      list([]),
      http.post('*/api/admin/invitations', () =>
        problem(400, { errors: { email: ['Someone with this email address already has an account.'] } }),
      ),
    )
    renderRoute('/admin/invitations')
    const user = userEvent.setup()

    await user.type(await screen.findByLabelText('Email address'), 'not-an-email')
    await user.click(screen.getByRole('button', { name: 'Create invitation' }))
    expect(await screen.findByText('Enter a valid email address.')).toBeInTheDocument()

    await user.clear(screen.getByLabelText('Email address'))
    await user.type(screen.getByLabelText('Email address'), 'admin@verso.test')
    await user.click(screen.getByRole('button', { name: 'Create invitation' }))
    expect(
      await screen.findByText('Someone with this email address already has an account.'),
    ).toBeInTheDocument()
  })

  it('lists invitations and revokes a pending one after confirmation', async () => {
    let revoked = false
    server.use(
      signedInAs(admin),
      http.get('*/api/admin/invitations', () =>
        HttpResponse.json({
          items: [revoked ? { ...pending, status: 'Revoked' } : pending, accepted],
          total: 2,
          page: 1,
          pageSize: 50,
        }),
      ),
      http.delete(`*/api/admin/invitations/${pending.id}`, () => {
        revoked = true
        return new HttpResponse(null, { status: 204 })
      }),
    )
    renderRoute('/admin/invitations')
    const user = userEvent.setup()

    const table = await screen.findByRole('table', { name: 'Invitations' })
    const joinedRow = within(table).getByRole('row', { name: /joined@verso\.test/ })
    expect(joinedRow).toHaveTextContent('Accepted')
    expect(within(joinedRow).queryByRole('button')).not.toBeInTheDocument() // only pending ones can be revoked

    await user.click(within(table).getByRole('button', { name: 'Revoke invitation for friend@verso.test' }))
    const dialog = await screen.findByRole('alertdialog', {
      name: 'Revoke the invitation for friend@verso.test?',
    })
    await user.click(within(dialog).getByRole('button', { name: 'Revoke' }))

    expect(await screen.findByText('Invitation revoked')).toBeInTheDocument()
    expect(await within(table).findByText('Revoked')).toBeInTheDocument()
    expect(revoked).toBe(true)
  })

  it('sends an expired invitation again and shows the new link, with no confirmation', async () => {
    const expired: InvitationSummary = { ...pending, status: 'Expired' }
    let sent = 0
    server.use(
      signedInAs(admin),
      list([expired, accepted]),
      http.post(`*/api/admin/invitations/${expired.id}/reinvite`, () => {
        sent += 1
        const response: CreatedInvitation = {
          invitation: { ...pending, id: '0193a4d2-0000-7000-8000-00000000b004' },
          link: 'http://localhost:8080/accept-invite?token=fresh456',
        }
        return HttpResponse.json(response, { status: 201 })
      }),
    )
    renderRoute('/admin/invitations')
    const user = userEvent.setup()

    const table = await screen.findByRole('table', { name: 'Invitations' })
    expect(
      within(within(table).getByRole('row', { name: /joined@verso\.test/ })).queryByRole('button', {
        name: /Re-invite/,
      }),
    ).not.toBeInTheDocument() // they already have an account
    await user.click(within(table).getByRole('button', { name: 'Re-invite friend@verso.test' }))

    expect(await screen.findByLabelText('Invitation link')).toHaveValue(
      'http://localhost:8080/accept-invite?token=fresh456',
    )
    expect(sent).toBe(1)
  })

  it('asks before sending a pending invitation again, because its current link stops working', async () => {
    let sent = 0
    server.use(
      signedInAs(admin),
      list([pending]),
      http.post(`*/api/admin/invitations/${pending.id}/reinvite`, () => {
        sent += 1
        const response: CreatedInvitation = {
          invitation: pending,
          link: 'http://localhost:8080/accept-invite?token=again789',
        }
        return HttpResponse.json(response, { status: 201 })
      }),
    )
    renderRoute('/admin/invitations')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Re-invite friend@verso.test' }))
    const dialog = await screen.findByRole('alertdialog', {
      name: 'Send friend@verso.test a new invitation?',
    })
    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    expect(sent).toBe(0)

    await user.click(screen.getByRole('button', { name: 'Re-invite friend@verso.test' }))
    await user.click(
      within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Send new invitation' }),
    )

    expect(await screen.findByLabelText('Invitation link')).toHaveValue(
      'http://localhost:8080/accept-invite?token=again789',
    )
    expect(sent).toBe(1)
  })

  it('shows why a re-invitation was refused', async () => {
    server.use(
      signedInAs(admin),
      list([{ ...pending, status: 'Revoked' }]),
      http.post(`*/api/admin/invitations/${pending.id}/reinvite`, () =>
        problem(400, {
          title: 'Validation failed',
          errors: { email: ['Someone with this email address already has an account.'] },
        }),
      ),
    )
    renderRoute('/admin/invitations')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Re-invite friend@verso.test' }))

    expect(await screen.findByText('Could not send the invitation again')).toBeInTheDocument()
  })

  it('shows the admin links in the sidebar', async () => {
    server.use(signedInAs(admin), list([]))
    renderRoute('/admin/invitations')

    expect(await screen.findByRole('link', { name: 'Users' })).toHaveAttribute('href', '/admin/users')
    expect(screen.getByRole('link', { name: 'Invitations' })).toHaveAttribute('href', '/admin/invitations')
  })
})
