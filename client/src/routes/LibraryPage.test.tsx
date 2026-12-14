import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it, vi } from 'vitest'
import { member, problem, signedInAs } from '@/test/auth-handlers'
import { copyList, hobbit, manySummaries, summaryOf } from '@/test/book-fixtures'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

describe('LibraryPage', () => {
  it('shows each book as a card with its flags, linking to the book', async () => {
    server.use(signedInAs(member), copyList([summaryOf(hobbit)]))
    renderRoute('/')

    const books = await screen.findByRole('list', { name: 'Books' })
    const link = within(books).getByRole('link', { name: 'The Hobbit' })
    expect(link).toHaveAttribute('href', `/books/${hobbit.id}`)
    expect(within(books).getByText('J. R. R. Tolkien')).toBeInTheDocument()
    expect(within(books).getByText('Signed')).toBeInTheDocument()
    expect(within(books).getByText('First edition')).toBeInTheDocument()
    expect(screen.getByText('1 book')).toBeInTheDocument()
  })

  it('shows a loading state, then an empty library with a way to add a book', async () => {
    server.use(signedInAs(member))
    renderRoute('/')

    expect(await screen.findByText('Loading books…')).toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'No books yet' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Add your first book' })).toHaveAttribute('href', '/books/new')
  })

  it('shows an error with a retry that loads the books', async () => {
    let calls = 0
    server.use(
      signedInAs(member),
      http.get('*/api/copies', () => {
        calls += 1
        return calls === 1
          ? problem(500, { title: 'Server error' })
          : HttpResponse.json({ items: [summaryOf(hobbit)], total: 1, page: 1, pageSize: 24 })
      }),
    )
    renderRoute('/')

    await userEvent.click(await screen.findByRole('button', { name: 'Try again' }))

    expect(await screen.findByRole('link', { name: 'The Hobbit' })).toBeInTheDocument()
  })

  it('keeps the page in the URL and asks the API for that page', async () => {
    const requestedPages: (string | null)[] = []
    server.use(
      signedInAs(member),
      http.get('*/api/copies', ({ request }) => {
        const page = new URL(request.url).searchParams.get('page')
        requestedPages.push(page)
        const items = manySummaries(30).slice(page === '2' ? 24 : 0, page === '2' ? 30 : 24)
        return HttpResponse.json({ items, total: 30, page: Number(page), pageSize: 24 })
      }),
    )
    const scrollTo = vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined)
    const { router } = renderRoute('/')

    expect(await screen.findByText('Page 1 of 2')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('link', { name: 'Next' }))
    // The new page starts at the top, not wherever the pager was.
    expect(scrollTo).toHaveBeenCalledWith({ top: 0, left: 0, behavior: 'instant' })

    expect(await screen.findByRole('link', { name: 'Book 30' })).toBeInTheDocument()
    expect(screen.getByText('Page 2 of 2')).toBeInTheDocument()
    expect(router.state.location.search).toBe('?page=2')
    expect(requestedPages).toEqual(['1', '2'])
  })
})
