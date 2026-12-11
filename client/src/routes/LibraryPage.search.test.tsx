import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { components } from '@/api/generated/schema'
import { member, problem, signedInAs } from '@/test/auth-handlers'
import { hobbit, summaryOf } from '@/test/book-fixtures'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

type CopySummary = components['schemas']['CopySummary']

const dune: CopySummary = {
  ...summaryOf(hobbit),
  id: '0193a4d2-0000-7000-8000-0000000000d1',
  title: 'Dune',
  authors: 'Frank Herbert',
  publicationYear: 1965,
  format: 'Paperback',
  isSigned: false,
  isFirstEdition: false,
  readingStatus: 'Reading',
}

/**
 * A fake GET /api/copies that records each request's query string and answers with the books whose title
 * contains `q` (or all of them), so tests can check both what was asked and what is shown.
 */
function libraryApi(books: CopySummary[] = [summaryOf(hobbit), dune]) {
  const requests: URLSearchParams[] = []
  const handler = http.get('*/api/copies', ({ request }) => {
    const params = new URL(request.url).searchParams
    requests.push(params)
    const q = params.get('q')?.toLowerCase()
    const items = q ? books.filter((b) => b.title.toLowerCase().includes(q)) : books
    return HttpResponse.json({ items, total: items.length, page: 1, pageSize: 24 })
  })
  return { handler, requests, last: () => requests.at(-1) }
}

const facets = http.get('*/api/facets', () =>
  HttpResponse.json({
    authors: [
      { value: 'Frank Herbert', count: 1 },
      { value: 'J. R. R. Tolkien', count: 1 },
    ],
    tags: [{ value: 'Fantasy', count: 1 }],
    locations: [{ value: 'Study', count: 2 }],
    formats: [
      { value: 'Hardcover', count: 1 },
      { value: 'Paperback', count: 1 },
    ],
  }),
)

describe('LibraryPage: search, filters, sort and view', () => {
  it('searches once typing pauses, keeps the search in the URL, and counts the matches', async () => {
    const api = libraryApi()
    server.use(signedInAs(member), api.handler)
    const { router } = renderRoute('/')
    const user = userEvent.setup()

    await screen.findByRole('link', { name: 'Dune' })
    await user.type(screen.getByRole('searchbox', { name: 'Search books' }), 'hobb')

    expect(await screen.findByText('1 match')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Dune' })).not.toBeInTheDocument()
    expect(router.state.location.search).toBe('?q=hobb')
    // Typing four letters asked the API once for them, not once per letter.
    expect(api.requests.map((r) => r.get('q'))).toEqual([null, 'hobb'])
  })

  it('keeps a filter change made while a search is still waiting to run', async () => {
    server.use(signedInAs(member), libraryApi().handler)
    const { router } = renderRoute('/?signed=true&rare=true')
    const user = userEvent.setup()

    await user.type(await screen.findByRole('searchbox', { name: 'Search books' }), 'hobb')
    await user.click(screen.getByRole('button', { name: 'Remove filter: Signed' })) // within the 300 ms
    await user.selectOptions(screen.getByRole('combobox', { name: 'Sort by' }), 'Title (A to Z)') // straight after

    expect(await screen.findByText('1 match')).toBeInTheDocument()
    expect(router.state.location.search).toBe('?q=hobb&rare=true&sort=Title&dir=Asc')
  })

  it('restores the search box and results with the back button', async () => {
    const api = libraryApi()
    server.use(signedInAs(member), api.handler)
    const { router } = renderRoute('/?q=dune')
    const user = userEvent.setup()

    const search = await screen.findByRole('searchbox', { name: 'Search books' })
    expect(search).toHaveValue('dune')
    await user.clear(search)
    await screen.findByText('2 books')
    expect(router.state.location.search).toBe('')

    await router.navigate(-1)

    expect(await screen.findByText('1 match')).toBeInTheDocument()
    expect(screen.getByRole('searchbox', { name: 'Search books' })).toHaveValue('dune')
  })

  it('sends the filters in the URL to the API and shows each as a removable chip', async () => {
    const api = libraryApi()
    server.use(signedInAs(member), api.handler)
    const { router } = renderRoute('/?signed=true&format=Hardcover&yearFrom=1930&yearTo=1940&page=2&bogus=1')
    const user = userEvent.setup()

    const chips = await screen.findByRole('list', { name: 'Active filters' })
    expect(
      within(chips)
        .getAllByRole('button')
        .map((b) => b.textContent),
    ).toEqual(['Hardcover', 'Signed', 'Published 1930 to 1940'])
    expect(Object.fromEntries(api.last() ?? [])).toEqual({
      signed: 'true',
      format: 'Hardcover',
      yearFrom: '1930',
      yearTo: '1940',
      page: '2',
      pageSize: '24',
    })

    await user.click(within(chips).getByRole('button', { name: 'Remove filter: Signed' }))

    // Removing a filter goes back to page 1, and drops what the page does not understand.
    expect(router.state.location.search).toBe('?format=Hardcover&yearFrom=1930&yearTo=1940')
    await user.click(screen.getByRole('button', { name: 'Clear filters' }))
    expect(router.state.location.search).toBe('')
  })

  it('applies filters chosen in the panel, offering the authors and tags the library has', async () => {
    server.use(signedInAs(member), libraryApi().handler, facets)
    const { router } = renderRoute('/?q=dune')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Filters' }))
    const panel = await screen.findByRole('dialog', { name: 'Filters' })
    await within(panel).findByRole('option', { name: 'Frank Herbert (1)' })
    await user.selectOptions(within(panel).getByLabelText('Author'), 'Frank Herbert')
    await user.selectOptions(within(panel).getByLabelText('Signed'), 'No')
    await user.type(within(panel).getByLabelText('From year'), '1960')
    await user.click(within(panel).getByRole('button', { name: 'Show results' }))

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(router.state.location.search).toBe('?q=dune&author=Frank+Herbert&signed=false&yearFrom=1960')
    expect(await screen.findByRole('button', { name: 'Filters (3 active)' })).toBeInTheDocument()
  })

  it('checks the filter form before applying it', async () => {
    server.use(signedInAs(member), libraryApi().handler, facets)
    const { router } = renderRoute('/')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Filters' }))
    const panel = await screen.findByRole('dialog', { name: 'Filters' })
    await user.type(within(panel).getByLabelText('From year'), '1990')
    await user.type(within(panel).getByLabelText('To year'), '1980')
    await user.click(within(panel).getByRole('button', { name: 'Show results' }))

    expect(await within(panel).findByText('The end year is before the start year.')).toBeInTheDocument()
    expect(router.state.location.search).toBe('')
  })

  it('still offers the filters when their choices cannot be loaded', async () => {
    server.use(
      signedInAs(member),
      libraryApi().handler,
      http.get('*/api/facets', () => problem(500, { title: 'Server error' })),
    )
    renderRoute('/?author=Frank+Herbert')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: /^Filters/ }))
    const panel = await screen.findByRole('dialog', { name: 'Filters' })

    expect(await within(panel).findByRole('alert')).toHaveTextContent('could not be loaded')
    expect(within(panel).getByLabelText('Author')).toHaveValue('Frank Herbert')
  })

  it('sorts from one drop-down, keeping the default order out of the URL', async () => {
    const api = libraryApi()
    server.use(signedInAs(member), api.handler)
    const { router } = renderRoute('/')
    const user = userEvent.setup()

    const sort = await screen.findByRole('combobox', { name: 'Sort by' })
    expect(sort).toHaveDisplayValue('Date added (newest first)')
    expect(within(sort).queryByRole('option', { name: 'Best match' })).not.toBeInTheDocument()

    await user.selectOptions(sort, 'Title (Z to A)')
    expect(router.state.location.search).toBe('?sort=Title&dir=Desc')
    await user.selectOptions(sort, 'Author (A to Z)')
    expect(router.state.location.search).toBe('?sort=Author&dir=Asc')
    expect(api.last()?.get('sort')).toBe('Author')
    await user.selectOptions(sort, 'Date added (newest first)')
    expect(router.state.location.search).toBe('')
  })

  it('offers "Best match" while searching, as the default', async () => {
    server.use(signedInAs(member), libraryApi().handler)
    renderRoute('/?q=dune')

    expect(await screen.findByRole('combobox', { name: 'Sort by' })).toHaveDisplayValue('Best match')
  })

  it('switches between the grid and a list, remembering the choice in the URL', async () => {
    server.use(signedInAs(member), libraryApi().handler)
    const { router } = renderRoute('/')
    const user = userEvent.setup()

    await screen.findByRole('list', { name: 'Books' })
    await user.click(screen.getByRole('button', { name: 'List' }))

    const table = screen.getByRole('table', { name: 'Books' })
    expect(within(table).getAllByRole('row')).toHaveLength(3) // header and two books
    expect(within(table).getByRole('link', { name: 'Dune' })).toHaveAttribute('href', `/books/${dune.id}`)
    expect(within(table).getByRole('cell', { name: 'Reading' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'List' })).toHaveAttribute('aria-pressed', 'true')
    expect(router.state.location.search).toBe('?view=list')
  })

  it('sorts the list view by clicking a column header, reversing on a second click', async () => {
    server.use(signedInAs(member), libraryApi().handler)
    const { router } = renderRoute('/?view=list')
    const user = userEvent.setup()

    const table = await screen.findByRole('table', { name: 'Books' })
    // Newest first is the default, which is not a column here, so no header is marked as sorted.
    expect(within(table).getByRole('columnheader', { name: 'Title' })).not.toHaveAttribute('aria-sort')

    await user.click(within(table).getByRole('button', { name: 'Title' }))
    expect(router.state.location.search).toBe('?sort=Title&dir=Asc&view=list')
    expect(within(table).getByRole('columnheader', { name: 'Title' })).toHaveAttribute(
      'aria-sort',
      'ascending',
    )

    await user.click(within(table).getByRole('button', { name: 'Title' }))
    expect(router.state.location.search).toBe('?sort=Title&dir=Desc&view=list')
    expect(within(table).getByRole('columnheader', { name: 'Title' })).toHaveAttribute(
      'aria-sort',
      'descending',
    )
    expect(screen.getByRole('combobox', { name: 'Sort by' })).toHaveDisplayValue('Title (Z to A)')
  })

  it('explains when nothing matches and clears the search and filters, keeping the sort', async () => {
    server.use(signedInAs(member), libraryApi().handler)
    const { router } = renderRoute('/?q=zzz&rare=true&sort=Title')
    const user = userEvent.setup()

    expect(await screen.findByRole('heading', { name: 'No matching books' })).toBeInTheDocument()
    expect(screen.getByText('0 matches')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Clear search and filters' }))

    expect(router.state.location.search).toBe('?sort=Title')
    expect(await screen.findByRole('link', { name: 'Dune' })).toBeInTheDocument()
    expect(screen.getByRole('searchbox', { name: 'Search books' })).toHaveValue('')
  })
})
