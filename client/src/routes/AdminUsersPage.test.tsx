import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { components } from '@/api/generated/schema'
import { admin, member, problem, signedInAs } from '@/test/auth-handlers'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

type UserSummary = components['schemas']['UserSummary']

const adminUser: UserSummary = {
  id: admin.id,
  email: admin.email,
  role: 'Admin',
  createdAt: '2026-01-02T10:00:00Z',
  disabledAt: null,
  mustChangePassword: false,
  libraryId: 'lib-home',
  libraryName: 'My library',
}
const reader: UserSummary = { ...adminUser, id: member.id, email: member.email, role: 'Member' }

type LibrarySummary = components['schemas']['LibrarySummary']
const home: LibrarySummary = {
  id: 'lib-home',
  name: 'My library',
  members: 2,
  books: 14,
  createdAt: '2026-01-02T10:00:00Z',
}
const office: LibrarySummary = {
  id: 'lib-office',
  name: 'Office',
  members: 0,
  books: 0,
  createdAt: '2026-02-02T10:00:00Z',
}

/** A fake user API that keeps disabled/enabled state, so the page's refetch shows the change. */
function usersApi(users: UserSummary[]) {
  const state = new Map(users.map((u) => [u.id, u]))
  const set = (id: string, disabledAt: string | null) => {
    const user = state.get(id)
    if (!user) return problem(404, { title: 'Not found.' })
    const updated = { ...user, disabledAt }
    state.set(id, updated)
    return HttpResponse.json(updated)
  }
  const libraries = [{ ...home }, { ...office }]
  return [
    http.get('*/api/admin/libraries', () => HttpResponse.json(libraries)),
    http.post('*/api/admin/libraries', async ({ request }) => {
      const { name } = (await request.json()) as { name: string }
      if (libraries.some((l) => l.name.toLowerCase() === name.toLowerCase()))
        return problem(400, {
          title: 'Validation failed',
          errors: { name: ['A library with this name already exists.'] },
        })
      const created = { id: `lib-${name}`, name, members: 0, books: 0, createdAt: '2026-12-14T10:00:00Z' }
      libraries.push(created)
      return HttpResponse.json(created, { status: 201 })
    }),
    http.delete('*/api/admin/libraries/:id', ({ params }) => {
      const index = libraries.findIndex((l) => l.id === params.id)
      if (index < 0) return problem(404, { title: 'Not found.' })
      libraries.splice(index, 1)
      return new HttpResponse(null, { status: 204 })
    }),
    http.put('*/api/admin/libraries/:id', async ({ params, request }) => {
      const { name } = (await request.json()) as { name: string }
      const library = libraries.find((l) => l.id === params.id)
      if (!library) return problem(404, { title: 'Not found.' })
      if (libraries.some((l) => l.id !== library.id && l.name.toLowerCase() === name.toLowerCase()))
        return problem(400, {
          title: 'Validation failed',
          errors: { name: ['A library with this name already exists.'] },
        })
      library.name = name
      for (const user of state.values()) {
        if (user.libraryId === library.id) state.set(user.id, { ...user, libraryName: name })
      }
      return HttpResponse.json(library)
    }),
    http.put('*/api/admin/users/:id/library', async ({ params, request }) => {
      const user = state.get(String(params.id))
      const { libraryId } = (await request.json()) as { libraryId: string }
      const target = libraries.find((l) => l.id === libraryId)
      if (!user || !target) return problem(404, { title: 'Not found.' })
      const updated = { ...user, libraryId: target.id, libraryName: target.name }
      state.set(user.id, updated)
      return HttpResponse.json(updated)
    }),
    http.get('*/api/admin/users', () =>
      HttpResponse.json({ items: [...state.values()], total: state.size, page: 1, pageSize: 50 }),
    ),
    http.post('*/api/admin/users/:id/disable', ({ params }) =>
      set(String(params.id), '2026-12-07T09:00:00Z'),
    ),
    http.put('*/api/admin/users/:id/role', async ({ params, request }) => {
      const user = state.get(String(params.id))
      if (!user) return problem(404, { title: 'Not found.' })
      const { role } = (await request.json()) as { role: UserSummary['role'] }
      const updated = { ...user, role }
      state.set(user.id, updated)
      return HttpResponse.json(updated)
    }),
    http.post('*/api/admin/users/:id/enable', ({ params }) => set(String(params.id), null)),
  ]
}

describe('AdminUsersPage', () => {
  it('lists users with role and status, and marks the signed-in admin', async () => {
    server.use(signedInAs(admin), ...usersApi([adminUser, reader]))
    renderRoute('/admin/users')

    const table = await screen.findByRole('table', { name: 'Users' })
    const adminRow = within(table).getByRole('row', { name: /admin@verso\.test/ })
    expect(adminRow).toHaveTextContent('You')
    expect(within(adminRow).queryByRole('button')).not.toBeInTheDocument() // no disabling yourself
    const readerRow = within(table).getByRole('row', { name: /reader@verso\.test/ })
    expect(readerRow).toHaveTextContent('Member')
    expect(readerRow).toHaveTextContent('Active')
  })

  it('changes a user’s role from the list, but not your own', async () => {
    server.use(signedInAs(admin), ...usersApi([adminUser, reader]))
    renderRoute('/admin/users')
    const user = userEvent.setup()

    const select = await screen.findByRole('combobox', { name: 'Role for reader@verso.test' })
    expect(screen.queryByRole('combobox', { name: 'Role for admin@verso.test' })).not.toBeInTheDocument()
    expect(
      within(select)
        .getAllByRole('option')
        .map((o) => o.textContent),
    ).toEqual(['Viewer', 'Member', 'Admin'])

    await user.selectOptions(select, 'Viewer')

    expect(await screen.findByText('Role changed')).toBeInTheDocument()
    expect(await screen.findByRole('combobox', { name: 'Role for reader@verso.test' })).toHaveValue('Viewer')
  })

  it('shows why a role change was refused', async () => {
    server.use(
      signedInAs(admin),
      // First, so it answers before the fake API's own role handler.
      http.put('*/api/admin/users/:id/role', () =>
        problem(409, { title: 'This is the last admin who can sign in, so it cannot be demoted.' }),
      ),
      ...usersApi([adminUser, reader]),
    )
    renderRoute('/admin/users')
    const user = userEvent.setup()

    await user.selectOptions(
      await screen.findByRole('combobox', { name: 'Role for reader@verso.test' }),
      'Admin',
    )

    expect(await screen.findByText('Could not change the role')).toBeInTheDocument()
    expect(screen.getByRole('combobox', { name: 'Role for reader@verso.test' })).toHaveValue('Member')
  })

  it('disables a user after confirmation, then enables them again', async () => {
    server.use(signedInAs(admin), ...usersApi([adminUser, reader]))
    renderRoute('/admin/users')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Disable reader@verso.test' }))
    const dialog = await screen.findByRole('alertdialog', { name: 'Disable reader@verso.test?' })
    await user.click(within(dialog).getByRole('button', { name: 'Disable' }))

    expect(await screen.findByText('User disabled')).toBeInTheDocument()
    const row = screen.getByRole('row', { name: /reader@verso\.test/ })
    expect(row).toHaveTextContent('Disabled')

    await user.click(within(row).getByRole('button', { name: 'Enable reader@verso.test' }))

    expect(await screen.findByText('User enabled')).toBeInTheDocument()
    expect(await within(row).findByText('Active')).toBeInTheDocument()
  })

  it('shows why the server refused', async () => {
    server.use(
      signedInAs(admin),
      // MSW uses the first matching handler, so this one goes before the fake API's own.
      http.post('*/api/admin/users/:id/disable', () =>
        problem(409, {
          title: 'Conflict.',
          detail: 'This is the last admin who can sign in, so it cannot be disabled.',
        }),
      ),
      ...usersApi([adminUser, reader]),
    )
    renderRoute('/admin/users')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Disable reader@verso.test' }))
    await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Disable' }))

    expect(await screen.findByText('Could not disable the user')).toBeInTheDocument()
    expect(screen.getByText(/last admin who can sign in/)).toBeInTheDocument()
  })

  it('shows an error with a retry when the list cannot load', async () => {
    server.use(
      signedInAs(admin),
      http.get('*/api/admin/users', () => problem(500, { title: 'Server error' })),
      http.get('*/api/admin/libraries', () => HttpResponse.json([home])),
    )
    renderRoute('/admin/users')

    expect(await screen.findByRole('button', { name: 'Try again' })).toBeInTheDocument()
  })

  it('is for admins only, and members do not see the admin links', async () => {
    server.use(signedInAs(member))
    renderRoute('/admin/users')

    expect(await screen.findByRole('heading', { name: 'Admins only' })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Users' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Invitations' })).not.toBeInTheDocument()
  })

  it('moves a user to another library from the list, but not yourself', async () => {
    server.use(signedInAs(admin), ...usersApi([adminUser, reader]))
    renderRoute('/admin/users')
    const user = userEvent.setup()

    const select = await screen.findByRole('combobox', { name: 'Library for reader@verso.test' })
    expect(screen.queryByRole('combobox', { name: 'Library for admin@verso.test' })).not.toBeInTheDocument()
    expect(select).toHaveValue('lib-home')

    await user.selectOptions(select, 'lib-office')

    expect(await screen.findByText('User moved')).toBeInTheDocument()
    expect(await screen.findByRole('combobox', { name: 'Library for reader@verso.test' })).toHaveValue(
      'lib-office',
    )
  })

  it('lists the libraries and adds one, showing the server’s message for a taken name', async () => {
    server.use(signedInAs(admin), ...usersApi([adminUser, reader]))
    renderRoute('/admin/users')
    const user = userEvent.setup()

    const form = await screen.findByRole('form', { name: 'New library' })
    expect(await screen.findByText('2 members')).toBeInTheDocument()

    await user.type(within(form).getByLabelText('Library name'), 'office')
    await user.click(within(form).getByRole('button', { name: 'Add library' }))
    expect(await screen.findByText('A library with this name already exists.')).toBeInTheDocument()

    await user.clear(within(form).getByLabelText('Library name'))
    await user.type(within(form).getByLabelText('Library name'), 'Cabin')
    await user.click(within(form).getByRole('button', { name: 'Add library' }))
    expect(await screen.findByText('Library created')).toBeInTheDocument()
  })

  it('renames a library, showing the server’s message for a taken name, and updates the users table', async () => {
    server.use(signedInAs(admin), ...usersApi([adminUser, reader]))
    renderRoute('/admin/users')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Rename Office' }))
    const form = screen.getByRole('form', { name: 'Rename Office' })
    expect(within(form).getByLabelText('New name')).toHaveValue('Office')

    await user.clear(within(form).getByLabelText('New name'))
    await user.type(within(form).getByLabelText('New name'), 'my library')
    await user.click(within(form).getByRole('button', { name: 'Save' }))
    expect(await screen.findByText('A library with this name already exists.')).toBeInTheDocument()

    await user.clear(within(form).getByLabelText('New name'))
    await user.type(within(form).getByLabelText('New name'), 'Studio')
    await user.click(within(form).getByRole('button', { name: 'Save' }))
    expect(await screen.findByText('Library renamed')).toBeInTheDocument()
    expect(await screen.findByRole('button', { name: 'Rename Studio' })).toBeInTheDocument()
    expect(screen.queryByRole('form', { name: /^Rename/ })).not.toBeInTheDocument()
  })

  it('shows a renamed library in the users table and lets you cancel a rename', async () => {
    server.use(signedInAs(admin), ...usersApi([adminUser, reader]))
    renderRoute('/admin/users')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Rename My library' }))
    await user.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByRole('form', { name: 'Rename My library' })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Rename My library' }))
    const form = screen.getByRole('form', { name: 'Rename My library' })
    await user.clear(within(form).getByLabelText('New name'))
    await user.type(within(form).getByLabelText('New name'), 'Family')
    await user.click(within(form).getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('button', { name: 'Rename Family' })).toBeInTheDocument()
    expect(await screen.findByRole('combobox', { name: 'Library for reader@verso.test' })).toHaveDisplayValue(
      'Family',
    )
  })

  it('deletes an empty library after confirming, and will not offer to delete one with users or books', async () => {
    server.use(signedInAs(admin), ...usersApi([adminUser, reader]))
    renderRoute('/admin/users')
    const user = userEvent.setup()

    expect(await screen.findByRole('button', { name: 'Delete My library' })).toBeDisabled()
    expect(screen.getByText('14 books')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Delete Office' }))
    const dialog = await screen.findByRole('alertdialog')
    expect(within(dialog).getByText('Delete the library Office?')).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Delete library' }))

    expect(await screen.findByText('Library deleted')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Delete Office' })).not.toBeInTheDocument()
  })

  it('keeps the library when the confirmation is cancelled', async () => {
    server.use(signedInAs(admin), ...usersApi([adminUser, reader]))
    renderRoute('/admin/users')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Delete Office' }))
    await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Cancel' }))

    expect(screen.getByRole('button', { name: 'Delete Office' })).toBeInTheDocument()
  })
})
