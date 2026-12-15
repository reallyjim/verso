import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { components } from '@/api/generated/schema'
import { admin, member, problem, signedInAs } from '@/test/auth-handlers'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

type Entry = components['schemas']['ActivityEntryDto']

const edited: Entry = {
  id: 'a1',
  occurredAt: '2026-12-15T10:30:00Z',
  userId: admin.id,
  userEmail: admin.email,
  action: 'CopyEdited',
  entityType: 'Copy',
  entityId: 'c-hobbit',
  summary: "Edited copy 'The Hobbit': Location, Personal notes",
  details: {
    changes: [
      { field: 'Location', old: 'Study', new: 'Attic' },
      { field: 'Personal notes', old: null, new: null },
    ],
  },
  copyPlace: 'InLibrary',
}
const trashed: Entry = {
  ...edited,
  id: 'a2',
  action: 'CopyTrashed',
  entityId: 'c-dune',
  summary: "Moved copy 'Dune' to the Trash",
  details: null,
  copyPlace: 'InTrash',
}
const purged: Entry = {
  id: 'a3',
  occurredAt: '2026-12-14T03:00:00Z',
  userId: null,
  userEmail: null,
  action: 'TrashPurged',
  entityType: 'Library',
  entityId: 'lib',
  summary: 'Purged 3 copies from the Trash',
  details: { count: 3 },
  copyPlace: null,
}
const gone: Entry = {
  ...edited,
  id: 'a4',
  entityId: 'c-gone',
  summary: "Added copy 'Gone'",
  details: null,
  copyPlace: null,
}

const users = [
  {
    id: admin.id,
    email: admin.email,
    role: 'Admin',
    createdAt: '2026-01-01T00:00:00Z',
    disabledAt: null,
    mustChangePassword: false,
    libraryId: 'lib',
    libraryName: 'Home',
  },
]

/** Fake activity API: records the query string of each request and answers with the given entries. */
function activityApi(entries: Entry[]) {
  const queries: URLSearchParams[] = []
  return {
    queries,
    handlers: [
      http.get('*/api/admin/activity', ({ request }) => {
        queries.push(new URL(request.url).searchParams)
        return HttpResponse.json({ items: entries, total: entries.length, page: 1, pageSize: 50 })
      }),
      http.get('*/api/admin/users', () =>
        HttpResponse.json({ items: users, total: users.length, page: 1, pageSize: 50 }),
      ),
    ],
  }
}

describe('ActivityPage', () => {
  it('lists the entries with time, user and summary, and shows automatic actions as System', async () => {
    server.use(signedInAs(admin), ...activityApi([edited, purged]).handlers)
    renderRoute('/admin/activity')

    const table = await screen.findByRole('table', { name: 'Activity log' })
    const editRow = within(table).getByRole('row', { name: /Edited copy 'The Hobbit'/ })
    expect(editRow).toHaveTextContent(admin.email)
    expect(editRow).toHaveTextContent('Location: Study → Attic')
    // Long fields show their name only: there is no value to show.
    expect(editRow).not.toHaveTextContent('Personal notes:')
    expect(within(table).getByRole('row', { name: /Purged 3 copies/ })).toHaveTextContent('System')
  })

  it('links to a book that is still in the library or the Trash, and to nothing when it is gone', async () => {
    server.use(signedInAs(admin), ...activityApi([edited, trashed, gone]).handlers)
    renderRoute('/admin/activity')

    const table = await screen.findByRole('table', { name: 'Activity log' })
    expect(
      within(within(table).getByRole('row', { name: /The Hobbit/ })).getByRole('link', { name: 'View book' }),
    ).toHaveAttribute('href', '/books/c-hobbit')
    expect(
      within(within(table).getByRole('row', { name: /Dune/ })).getByRole('link', { name: 'In the Trash' }),
    ).toHaveAttribute('href', '/trash')
    expect(
      within(within(table).getByRole('row', { name: /Gone/ })).queryByRole('link'),
    ).not.toBeInTheDocument()
  })

  it('reads the filters from the URL and sends them to the API', async () => {
    const api = activityApi([edited])
    server.use(signedInAs(admin), ...api.handlers)
    renderRoute(
      '/admin/activity?user=system&action=Exported&from=2026-12-01&entityId=0193a4d2-0000-7000-8000-000000000001',
    )

    await screen.findByRole('table', { name: 'Activity log' })

    const query = api.queries[0]
    expect(query?.get('user')).toBe('system')
    expect(query?.get('action')).toBe('Exported')
    expect(query?.get('from')).toBe('2026-12-01')
    expect(query?.get('entityId')).toBe('0193a4d2-0000-7000-8000-000000000001')
    expect(screen.getByLabelText('User')).toHaveValue('system')
    expect(screen.getByText('Showing the history of one book.')).toBeInTheDocument()
  })

  it('puts a chosen filter in the URL and asks again', async () => {
    const api = activityApi([edited])
    server.use(signedInAs(admin), ...api.handlers)
    const { router } = renderRoute('/admin/activity?page=2')
    await screen.findByRole('table', { name: 'Activity log' })

    await userEvent.selectOptions(screen.getByLabelText('Action'), 'Book edited')

    expect(router.state.location.search).toBe('?action=CopyEdited')
    await screen.findByRole('button', { name: 'Clear filters' })
    expect(api.queries.at(-1)?.get('action')).toBe('CopyEdited')
    expect(api.queries.at(-1)?.get('page')).toBe('1')

    await userEvent.click(screen.getByRole('button', { name: 'Clear filters' }))
    expect(router.state.location.search).toBe('')
  })

  it('says so when nothing matches, and when the log is empty', async () => {
    server.use(signedInAs(admin), ...activityApi([]).handlers)
    renderRoute('/admin/activity?action=Exported')
    expect(await screen.findByRole('heading', { name: 'No matching activity' })).toBeInTheDocument()
  })

  it('shows the empty state when there is no activity at all', async () => {
    server.use(signedInAs(admin), ...activityApi([]).handlers)
    renderRoute('/admin/activity')
    expect(await screen.findByRole('heading', { name: 'Nothing has happened yet' })).toBeInTheDocument()
  })

  it('shows an error with a retry', async () => {
    let fail = true
    server.use(
      signedInAs(admin),
      http.get('*/api/admin/users', () =>
        HttpResponse.json({ items: users, total: 1, page: 1, pageSize: 50 }),
      ),
      http.get('*/api/admin/activity', () =>
        fail
          ? problem(500, { title: 'Server error' })
          : HttpResponse.json({ items: [edited], total: 1, page: 1, pageSize: 50 }),
      ),
    )
    renderRoute('/admin/activity')

    await screen.findByText('Something went wrong')
    fail = false
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))
    expect(await screen.findByRole('table', { name: 'Activity log' })).toBeInTheDocument()
  })

  it('is for admins only', async () => {
    server.use(signedInAs(member))
    renderRoute('/admin/activity')

    expect(await screen.findByRole('heading', { name: 'Admins only' })).toBeInTheDocument()
  })

  it('has a link in the Admin menu', async () => {
    server.use(signedInAs(admin), ...activityApi([]).handlers)
    renderRoute('/admin/activity')

    expect(await screen.findByRole('link', { name: 'Activity' })).toHaveAttribute('href', '/admin/activity')
  })
})
