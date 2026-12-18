import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { hobbit, summaryOf } from '@/test/book-fixtures'
import { member, signedInAs } from '@/test/auth-handlers'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

const counts = (values: Record<string, number>) =>
  http.get('*/api/attention', () =>
    HttpResponse.json({ checks: Object.entries(values).map(([check, count]) => ({ check, count })) }),
  )

const allClear = {
  'no-cover': 0,
  'no-year': 0,
  'no-format': 0,
  'signed-no-notes': 0,
  'possible-duplicates': 0,
}

const noYear = { ...summaryOf(hobbit), publicationYear: null }

const duneCopy = {
  copyId: 'c1',
  editionId: 'e1',
  title: 'Dune',
  isbn13: '9780441172719',
  publicationYear: 1990,
  format: 'Paperback',
  publisher: 'Ace',
  location: 'Study',
  tags: ['Sci-Fi'],
  createdAt: '2026-01-02T00:00:00Z',
  hasNotes: true,
  coverImageId: null,
  coverStatus: 'NotFound',
}
const secondDune = {
  ...duneCopy,
  copyId: 'c2',
  location: null,
  tags: [],
  hasNotes: false,
  createdAt: '2026-02-03T00:00:00Z',
}
const thirdDune = { ...secondDune, copyId: 'c3' }

/** Answers each check's rows and records the requests, so a test can see what the page asked for. */
function rows(requests: URL[] = [], copies: object[] = [duneCopy, secondDune]) {
  return http.get('*/api/attention/:check', ({ request, params }) => {
    requests.push(new URL(request.url))
    const duplicates = params.check === 'possible-duplicates'
    return HttpResponse.json({
      check: params.check,
      total: 1,
      page: 1,
      pageSize: 10,
      copies: duplicates ? [] : [noYear],
      groups: duplicates ? [{ title: 'Dune', authors: 'Frank Herbert', copies }] : [],
    })
  })
}

describe('AttentionPage', () => {
  it('shows each check with its count, and says when there is nothing to fix', async () => {
    server.use(signedInAs(member), counts({ ...allClear, 'no-year': 3 }), rows())
    renderRoute('/attention')

    const noYearCard = await screen.findByRole('region', { name: /No publication year/ })
    expect(within(noYearCard).getByText('3')).toBeInTheDocument()
    const covers = screen.getByRole('region', { name: /No cover/ })
    expect(within(covers).getByText('Nothing to fix')).toBeInTheDocument()
    expect(within(covers).getByRole('button')).toBeDisabled()
  })

  it('reads "No matches" instead when a search narrows the counts', async () => {
    server.use(signedInAs(member), counts(allClear), rows())
    renderRoute('/attention?q=zzz')

    const covers = await screen.findByRole('region', { name: /No cover/ })
    expect(within(covers).getByText('No matches')).toBeInTheDocument()
  })

  it('opens a card to list its books with a link to fix each one', async () => {
    const requests: URL[] = []
    server.use(signedInAs(member), counts({ ...allClear, 'no-year': 1 }), rows(requests))
    renderRoute('/attention')
    const user = userEvent.setup()

    const closed = await screen.findByRole('region', { name: /No publication year/ })
    await user.click(within(closed).getByRole('button'))

    const card = await screen.findByRole('region', { name: /No publication year/ })
    expect(await within(card).findByRole('link', { name: 'Edit The Hobbit' })).toHaveAttribute(
      'href',
      `/books/${hobbit.id}/edit`,
    )
    expect(requests).toHaveLength(1)
    expect(requests[0]?.pathname).toBe('/api/attention/no-year')
    expect(requests[0]?.searchParams.get('sort')).toBe('DateAdded')
  })

  it('offers Refresh cover only on the No cover card', async () => {
    server.use(signedInAs(member), counts({ ...allClear, 'no-cover': 1 }), rows())
    renderRoute('/attention?open=no-cover')

    expect(await screen.findByRole('button', { name: 'Refresh cover for The Hobbit' })).toBeInTheDocument()
  })

  it('lists the copies of a possible-duplicate group side by side', async () => {
    server.use(signedInAs(member), counts({ ...allClear, 'possible-duplicates': 1 }), rows())
    renderRoute('/attention?open=possible-duplicates')

    const card = await screen.findByRole('region', { name: /Possible duplicates/ })
    const first = (await within(card).findByText('Study')).closest('li') as HTMLElement
    expect(within(first).getByText('9780441172719')).toBeInTheDocument()
    expect(within(first).getByText('Sci-Fi')).toBeInTheDocument()
    expect(within(first).getByText('Has notes')).toBeInTheDocument()
    expect(within(first).getByRole('link', { name: /Edit Dune/ })).toHaveAttribute('href', '/books/c1/edit')
    expect(within(card).getAllByText('None')).toHaveLength(1) // the second copy has no notes
  })

  it('marks a group "Both are real" and Undo takes the decision back', async () => {
    const posted: unknown[] = []
    const undone: string[][] = []
    server.use(
      signedInAs(member),
      counts({ ...allClear, 'possible-duplicates': 1 }),
      rows(),
      http.post('*/api/attention/duplicate-dismissals', async ({ request }) => {
        posted.push(await request.json())
        return new HttpResponse(null, { status: 204 })
      }),
      http.delete('*/api/attention/duplicate-dismissals', ({ request }) => {
        undone.push(new URL(request.url).searchParams.getAll('copyIds'))
        return new HttpResponse(null, { status: 204 })
      }),
    )
    renderRoute('/attention?open=possible-duplicates')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /Both are real/ }))

    expect(await screen.findByText('Marked as not duplicates')).toBeInTheDocument()
    expect(posted).toEqual([{ copyIds: ['c1', 'c2'] }])
    // fireEvent, not userEvent: Radix's toast swipe handling needs pointer APIs that jsdom lacks.
    fireEvent.click(screen.getByRole('button', { name: 'Undo' }))
    await waitFor(() => {
      expect(undone).toEqual([['c1', 'c2']])
    })
  })

  it('says "All are real" for a group of three or more', async () => {
    server.use(
      signedInAs(member),
      counts({ ...allClear, 'possible-duplicates': 1 }),
      rows([], [duneCopy, secondDune, thirdDune]),
    )
    renderRoute('/attention?open=possible-duplicates')

    expect(await screen.findByRole('button', { name: /All are real/ })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Both are real/ })).not.toBeInTheDocument()
  })

  it('asks before deleting one copy of a group, deletes it, and Undo restores it', async () => {
    const deleted: string[] = []
    const restored: string[] = []
    server.use(
      signedInAs(member),
      counts({ ...allClear, 'possible-duplicates': 1 }),
      rows(),
      http.delete('*/api/copies/:id', ({ params }) => {
        deleted.push(String(params.id))
        return new HttpResponse(null, { status: 204 })
      }),
      http.post('*/api/trash/:id/restore', ({ params }) => {
        restored.push(String(params.id))
        return HttpResponse.json(hobbit)
      }),
    )
    renderRoute('/attention?open=possible-duplicates')
    const user = userEvent.setup()

    const buttons = await screen.findAllByRole('button', { name: /^Delete Dune/ })
    await user.click(buttons[1] as HTMLElement)
    const dialog = await screen.findByRole('alertdialog')
    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    expect(deleted).toEqual([])

    await user.click(screen.getAllByRole('button', { name: /^Delete Dune/ })[1] as HTMLElement)
    await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Delete' }))

    expect(await screen.findByText('Book deleted')).toBeInTheDocument()
    expect(deleted).toEqual(['c2'])
    fireEvent.click(screen.getByRole('button', { name: 'Undo' }))
    await waitFor(() => {
      expect(restored).toEqual(['c2'])
    })
  })

  it('hides a check turned off in the URL, and the toggle puts it back', async () => {
    server.use(signedInAs(member), counts({ ...allClear, 'no-year': 2 }), rows())
    renderRoute('/attention?checks=no-year')
    const user = userEvent.setup()

    expect(await screen.findByRole('region', { name: /No publication year/ })).toBeInTheDocument()
    expect(screen.queryByRole('region', { name: /No cover/ })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'No cover', pressed: false }))
    expect(await screen.findByRole('region', { name: /No cover/ })).toBeInTheDocument()
  })

  it('shows an error with a retry when the counts fail', async () => {
    server.use(
      signedInAs(member),
      http.get('*/api/attention', () => HttpResponse.json({}, { status: 500 })),
    )
    renderRoute('/attention')

    expect(await screen.findByRole('button', { name: /try again|retry/i })).toBeInTheDocument()
  })
})
