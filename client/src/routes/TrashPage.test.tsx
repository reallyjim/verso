import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { components } from '@/api/generated/schema'
import { member, problem, signedInAs } from '@/test/auth-handlers'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

type TrashItem = components['schemas']['TrashItem']

const dune: TrashItem = {
  copyId: 'c-dune',
  editionId: 'e-dune',
  title: 'Dune',
  author: 'Frank Herbert',
  deletedByEmail: 'reader@verso.test',
  deletedAt: '2026-12-10T09:00:00Z',
  daysLeft: 26,
}
const hobbit: TrashItem = {
  ...dune,
  copyId: 'c-hobbit',
  title: 'The Hobbit',
  author: null,
  deletedByEmail: null,
  daysLeft: 1,
}

/** A fake Trash API that keeps its own list, so the page's refetch after each action shows the change. */
function trashApi(items: TrashItem[]) {
  let current = [...items]
  const calls: string[] = []
  return {
    calls,
    handlers: [
      http.get('*/api/trash', () =>
        HttpResponse.json({ items: current, total: current.length, page: 1, pageSize: 24 }),
      ),
      http.post('*/api/trash/empty', () => {
        calls.push('empty')
        const deleted = current.length
        current = []
        return HttpResponse.json({ deleted })
      }),
      http.post('*/api/trash/:id/restore', ({ params }) => {
        calls.push(`restore ${String(params.id)}`)
        current = current.filter((i) => i.copyId !== params.id)
        return HttpResponse.json({})
      }),
      http.delete('*/api/trash/:id', ({ params }) => {
        calls.push(`delete ${String(params.id)}`)
        current = current.filter((i) => i.copyId !== params.id)
        return new HttpResponse(null, { status: 204 })
      }),
    ],
  }
}

describe('TrashPage', () => {
  it('lists deleted books with who deleted them, when, and the days left', async () => {
    server.use(signedInAs(member), ...trashApi([dune, hobbit]).handlers)
    renderRoute('/trash')

    const table = await screen.findByRole('table', { name: 'Deleted books' })
    const duneRow = within(table).getByRole('row', { name: /Dune/ })
    expect(duneRow).toHaveTextContent('Frank Herbert')
    expect(duneRow).toHaveTextContent('reader@verso.test')
    expect(duneRow).toHaveTextContent('26 days left')
    const hobbitRow = within(table).getByRole('row', { name: /The Hobbit/ })
    expect(hobbitRow).toHaveTextContent('Unknown author')
    expect(hobbitRow).toHaveTextContent('1 day left')
  })

  it('shows a loading state, then an empty Trash without an Empty button', async () => {
    server.use(signedInAs(member), ...trashApi([]).handlers)
    renderRoute('/trash')

    expect(await screen.findByText('Loading the Trash…')).toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'The Trash is empty' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Empty trash' })).not.toBeInTheDocument()
  })

  it('shows an error with a retry', async () => {
    let calls = 0
    server.use(
      signedInAs(member),
      http.get('*/api/trash', () => {
        calls += 1
        return calls === 1
          ? problem(500, { title: 'Server error' })
          : HttpResponse.json({ items: [dune], total: 1, page: 1, pageSize: 24 })
      }),
    )
    renderRoute('/trash')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Try again' }))

    expect(await screen.findByRole('table', { name: 'Deleted books' })).toBeInTheDocument()
  })

  it('restores a book right away', async () => {
    const api = trashApi([dune, hobbit])
    server.use(signedInAs(member), ...api.handlers)
    renderRoute('/trash')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Restore Dune' }))

    expect(await screen.findByText('Book restored')).toBeInTheDocument()
    expect(api.calls).toEqual(['restore c-dune'])
    expect(screen.queryByRole('row', { name: /Dune/ })).not.toBeInTheDocument()
    expect(screen.getByRole('row', { name: /The Hobbit/ })).toBeInTheDocument()
  })

  it('asks before deleting forever, and does nothing when cancelled', async () => {
    const api = trashApi([dune])
    server.use(signedInAs(member), ...api.handlers)
    renderRoute('/trash')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Delete Dune forever' }))
    const dialog = await screen.findByRole('alertdialog', { name: /Delete .Dune. forever\?/ })
    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    expect(api.calls).toEqual([])

    await user.click(screen.getByRole('button', { name: 'Delete Dune forever' }))
    await user.click(
      within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Delete forever' }),
    )

    expect(await screen.findByText('Book deleted forever')).toBeInTheDocument()
    expect(api.calls).toEqual(['delete c-dune'])
    expect(await screen.findByRole('heading', { name: 'The Trash is empty' })).toBeInTheDocument()
  })

  it('asks before emptying the Trash, then says how many books were deleted', async () => {
    const api = trashApi([dune, hobbit])
    server.use(signedInAs(member), ...api.handlers)
    renderRoute('/trash')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Empty trash' }))
    const dialog = await screen.findByRole('alertdialog', { name: 'Empty the Trash?' })
    expect(dialog).toHaveTextContent('2 books')
    await user.click(within(dialog).getByRole('button', { name: 'Empty trash' }))

    expect(await screen.findByText('Trash emptied')).toBeInTheDocument()
    expect(screen.getByText('2 books deleted forever.')).toBeInTheDocument()
    expect(api.calls).toEqual(['empty'])
  })

  it('tells you when a book was already restored elsewhere, and refreshes the list', async () => {
    server.use(
      signedInAs(member),
      http.post('*/api/trash/:id/restore', () => problem(404, { title: 'This book is not in the Trash.' })),
      ...trashApi([dune]).handlers,
    )
    renderRoute('/trash')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Restore Dune' }))

    expect(await screen.findByText('Could not restore the book')).toBeInTheDocument()
    expect(screen.getByText('This book is not in the Trash.')).toBeInTheDocument()
  })
})
