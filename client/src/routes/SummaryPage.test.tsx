import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { delay, http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { member, problem, signedInAs } from '@/test/auth-handlers'
import { summaryAnswer, summaryData } from '@/test/book-fixtures'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

describe('SummaryPage', () => {
  it('shows every section from the one summary request, with links into the library', async () => {
    server.use(signedInAs(member), summaryAnswer(summaryData))
    renderRoute('/summary')

    expect(await screen.findByRole('heading', { name: 'Summary' })).toBeInTheDocument()
    expect(await screen.findByText('5 books')).toBeInTheDocument()

    const editions = screen.getByRole('region', { name: 'Oldest and newest editions' })
    expect(within(editions).getByText(/Based on 4 of 5 editions/)).toBeInTheDocument()
    expect(within(editions).getByRole('link', { name: /The Hobbit/ })).toHaveAttribute('href', '/books/c-1')
    expect(within(editions).getByText('Unknown author')).toBeInTheDocument()

    const authors = screen.getByRole('region', { name: 'Most popular authors' })
    const leGuin = within(authors).getByRole('link', { name: /Ursula K. Le Guin/ })
    expect(leGuin).toHaveAttribute('href', '/?author=Ursula+K.+Le+Guin')
    expect(leGuin).toHaveTextContent('2 copies · 2 editions')

    const eras = screen.getByRole('region', { name: 'Books by era' })
    expect(within(eras).getByRole('link', { name: 'Before 1900: 1' })).toHaveAttribute(
      'href',
      '/?yearTo=1899',
    )
    expect(within(eras).getByRole('link', { name: '1910s: 2' })).toHaveAttribute(
      'href',
      '/?yearFrom=1910&yearTo=1919',
    )
    expect(within(eras).getByRole('link', { name: '1900s: 0' })).toBeInTheDocument() // an empty decade shows as zero

    const formats = screen.getByRole('region', { name: 'Format mix' })
    const hardcover = within(formats).getByRole('link', { name: /Hardcover/ })
    expect(hardcover).toHaveTextContent('3 · 75%')
    expect(hardcover).toHaveAttribute('href', '/?format=Hardcover')

    const signed = screen.getByRole('region', { name: 'Signed books' })
    expect(within(signed).getByText('2 of 5 copies (40%) are signed.')).toBeInTheDocument()
    expect(within(signed).getByText('At the launch')).toBeInTheDocument()
    expect(within(signed).getByRole('link', { name: 'View all signed' })).toHaveAttribute(
      'href',
      '/?signed=true',
    )
  })

  it('shows one empty state with a link to add a book when the library has no copies', async () => {
    server.use(
      signedInAs(member),
      summaryAnswer({
        ...summaryData,
        totalCopies: 0,
        editionsTotal: 0,
        editionsWithYear: 0,
        oldest: [],
        newest: [],
        authors: [],
        eras: [],
        formats: [],
        signed: { count: 0, recent: [] },
      }),
    )
    renderRoute('/summary')

    expect(await screen.findByRole('heading', { name: 'Nothing to summarize yet' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Add a book' })).toHaveAttribute('href', '/books/new')
    expect(screen.queryByRole('region', { name: 'Signed books' })).not.toBeInTheDocument()
  })

  it('says so in a card that has nothing to show, without blanking the others', async () => {
    server.use(
      signedInAs(member),
      summaryAnswer({ ...summaryData, signed: { count: 0, recent: [] }, formats: [] }),
    )
    renderRoute('/summary')

    expect(await screen.findByText('No signed copies yet.')).toBeInTheDocument()
    expect(
      within(screen.getByRole('region', { name: 'Format mix' })).getByText('No book has a format yet.'),
    ).toBeInTheDocument()
    expect(screen.getByRole('link', { name: /Ursula K. Le Guin/ })).toBeInTheDocument()
  })

  it('shows a loading state in each card, then an error with a retry that works', async () => {
    let fail = true
    server.use(
      signedInAs(member),
      http.get('*/api/summary', async () => {
        await delay(100) // long enough for the loading state to be seen
        return fail
          ? problem(500, { title: 'Server error', detail: 'The database is down.' })
          : HttpResponse.json(summaryData)
      }),
    )
    renderRoute('/summary')
    const user = userEvent.setup()

    expect((await screen.findAllByRole('status', { name: /^Loading/ })).length).toBe(5)
    const authors = await screen.findByRole('region', { name: 'Most popular authors' })
    // Each card shows the failure itself, with its own way to try again.
    const retry = await within(authors).findByRole('button', { name: 'Try again' })
    expect(within(authors).getByText('The database is down.')).toBeInTheDocument()

    fail = false
    await user.click(retry)

    expect(await within(authors).findByRole('link', { name: /Ursula K. Le Guin/ })).toBeInTheDocument()
  })

  it('is linked from the main navigation', async () => {
    server.use(signedInAs(member), summaryAnswer(summaryData))
    renderRoute('/summary')

    expect(await screen.findByRole('link', { name: 'Summary' })).toHaveAttribute('href', '/summary')
  })
})
