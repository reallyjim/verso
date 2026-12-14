import { screen, within } from '@testing-library/react'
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

/** Answers each check's rows and records the requests, so a test can see what the page asked for. */
function rows(requests: URL[] = []) {
  return http.get('*/api/attention/:check', ({ request, params }) => {
    requests.push(new URL(request.url))
    const duplicates = params.check === 'possible-duplicates'
    return HttpResponse.json({
      check: params.check,
      total: duplicates ? 1 : 1,
      page: 1,
      pageSize: 10,
      copies: duplicates ? [] : [noYear],
      groups: duplicates
        ? [
            {
              title: 'Dune',
              authors: 'Frank Herbert',
              editions: [
                {
                  editionId: 'e1',
                  title: 'Dune',
                  isbn13: '9780441172719',
                  publicationYear: 1990,
                  format: 'Paperback',
                  publisher: 'Ace',
                  copies: 1,
                  firstCopyId: 'c1',
                },
                {
                  editionId: 'e2',
                  title: 'Dune',
                  isbn13: '9780593099322',
                  publicationYear: 2019,
                  format: 'Hardcover',
                  publisher: null,
                  copies: 2,
                  firstCopyId: 'c2',
                },
              ],
            },
          ]
        : [],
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

  it('lists the editions of a possible-duplicate group', async () => {
    server.use(signedInAs(member), counts({ ...allClear, 'possible-duplicates': 1 }), rows())
    renderRoute('/attention?open=possible-duplicates')

    const card = await screen.findByRole('region', { name: /Possible duplicates/ })
    expect(await within(card).findByText(/9780441172719/)).toHaveTextContent(
      'Paperback · 1990 · Ace · 1 copy',
    )
    expect(within(card).getByText(/9780593099322/)).toHaveTextContent('2 copies')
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
