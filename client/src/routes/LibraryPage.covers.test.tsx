import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { member, signedInAs } from '@/test/auth-handlers'
import { copyList, hobbit, summaryOf } from '@/test/book-fixtures'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

describe('LibraryPage: covers (docs/SPEC.md 10)', () => {
  it('draws the placeholder with title and author for a book without a cover, and marks a cover from another edition', async () => {
    const noCover = {
      ...summaryOf(hobbit),
      id: 'a',
      title: 'Beowulf',
      authors: 'Anonymous',
      coverImageId: null,
      coverStatus: 'NotFound' as const,
      coverSource: null,
    }
    const borrowed = { ...summaryOf(hobbit), id: 'b', title: 'Dune', coverSource: 'OtherEdition' as const }
    server.use(signedInAs(member), copyList([noCover, borrowed]))
    renderRoute('/')

    const books = await screen.findByRole('list', { name: 'Books' })
    const beowulf = within(books).getByRole('link', { name: 'Beowulf' }).closest('article')
    expect(beowulf).toHaveTextContent('BeowulfAnonymousBeowulf') // the placeholder draws title and author, then the card's own text
    expect(within(beowulf as HTMLElement).queryByRole('img')).not.toBeInTheDocument()
    const dune = within(books).getByRole('link', { name: 'Dune' }).closest('article') as HTMLElement
    expect(within(dune).getByRole('img', { name: 'Cover from another edition' })).toBeInTheDocument()
    expect(
      within(beowulf as HTMLElement).queryByRole('img', { name: 'Cover from another edition' }),
    ).not.toBeInTheDocument()
  })

  it('asks again while a cover is pending and swaps it in when it arrives', async () => {
    let answers = 0
    server.use(
      signedInAs(member),
      http.get('*/api/copies', () => {
        answers += 1
        const item =
          answers === 1
            ? { ...summaryOf(hobbit), coverImageId: null, coverStatus: 'Pending' as const, coverSource: null }
            : summaryOf(hobbit)
        return HttpResponse.json({ items: [item], total: 1, page: 1, pageSize: 24 })
      }),
    )
    renderRoute('/')

    const books = await screen.findByRole('list', { name: 'Books' })
    expect(within(books).queryByRole('img')).not.toBeInTheDocument()
    expect(
      await within(books).findByRole('img', { name: 'Cover of The Hobbit' }, { timeout: 5000 }),
    ).toBeInTheDocument()
    expect(answers).toBe(2)
  }, 10_000)

  it('finds missing covers from the menu and says how many books it is looking for', async () => {
    const answers = [3, 1, 0]
    server.use(
      signedInAs(member),
      http.post('*/api/covers/find-missing', () => HttpResponse.json({ queued: answers.shift() ?? 0 })),
    )
    renderRoute('/')
    const user = userEvent.setup()

    for (const expected of ['Looking for 3 covers', 'Looking for 1 cover', 'No missing covers to look for']) {
      await user.click(await screen.findByRole('button', { name: 'More library actions' }))
      await user.click(await screen.findByRole('menuitem', { name: 'Find missing covers' }))
      expect(await screen.findByText(expected)).toBeInTheDocument()
    }
  })
})
