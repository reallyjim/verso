import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { member, problem, signedInAs } from '@/test/auth-handlers'
import { hobbit, summaryOf } from '@/test/book-fixtures'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

/** A fake list endpoint that knows a library of `total` books, `matching` of which match any filter. */
function counts(total: number, matching = total) {
  return http.get('*/api/copies', ({ request }) => {
    const params = new URL(request.url).searchParams
    const filtered = [...params.keys()].some((name) => !['page', 'pageSize', 'sort', 'dir'].includes(name))
    const count = filtered ? matching : total
    return HttpResponse.json({
      items: count > 0 ? [summaryOf(hobbit)] : [],
      total: count,
      page: 1,
      pageSize: 1,
    })
  })
}

const downloadLink = () => screen.findByRole('link', { name: /^Download/ })

describe('ExportPage', () => {
  it('exports the whole library as JSON by default, or as CSV', async () => {
    server.use(signedInAs(member), counts(12))
    renderRoute('/export')
    const user = userEvent.setup()

    const link = await downloadLink()
    expect(link).toHaveAccessibleName('Download 12 books')
    expect(link).toHaveAttribute('href', '/api/export?fileFormat=Json')
    expect(link).toHaveAttribute('download')
    // Opened without filters, there is nothing to choose about which books.
    expect(screen.queryByRole('radio', { name: /whole library/ })).not.toBeInTheDocument()

    await user.click(screen.getByRole('radio', { name: 'CSV' }))

    expect(link).toHaveAttribute('href', '/api/export?fileFormat=Csv')
  })

  it('offers only the library page’s current results, with its filters and sort', async () => {
    server.use(signedInAs(member), counts(12, 3))
    renderRoute('/export?q=earthsea&signed=true&sort=Title&page=2&view=list')
    const user = userEvent.setup()

    const link = await downloadLink()
    const current = screen.getByRole('radio', { name: 'Only the current results (3 books)' })
    expect(current).toBeChecked()
    expect(current).toHaveAccessibleDescription('Search: “earthsea” · Signed')
    expect(link).toHaveAccessibleName('Download 3 books')
    expect(link).toHaveAttribute('href', '/api/export?q=earthsea&signed=true&sort=Title&fileFormat=Json')

    await user.click(screen.getByRole('radio', { name: 'The whole library (12 books)' }))

    // The sort still applies, so the file lists the books in the order the library page showed them.
    expect(link).toHaveAttribute('href', '/api/export?sort=Title&fileFormat=Json')
    expect(link).toHaveAccessibleName('Download 12 books')
  })

  it('says so when the library is empty', async () => {
    server.use(signedInAs(member), counts(0))
    renderRoute('/export')

    expect(await screen.findByText(/no books yet/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Add a book' })).toHaveAttribute('href', '/books/new')
    expect(screen.queryByRole('link', { name: /^Download/ })).not.toBeInTheDocument()
  })

  it('shows an error when the library cannot be counted', async () => {
    server.use(
      signedInAs(member),
      http.get('*/api/copies', () => problem(500, { title: 'Server error' })),
    )
    renderRoute('/export')

    expect(await screen.findByRole('button', { name: 'Try again' })).toBeInTheDocument()
  })

  it('is reached from the library page with its search, filters and sort, but not its page or view', async () => {
    server.use(signedInAs(member), counts(12, 3))
    renderRoute('/?q=earthsea&signed=true&sort=Title&page=2&view=list')

    const page = await screen.findByRole('region', { name: 'Library' })
    // The page's own link (the sidebar's "Export" has no filters).
    expect(within(page).getByRole('link', { name: 'Export' })).toHaveAttribute(
      'href',
      '/export?q=earthsea&signed=true&sort=Title',
    )
  })
})
