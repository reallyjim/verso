import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { delay, http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { components } from '@/api/generated/schema'
import { member, signedInAs } from '@/test/auth-handlers'
import { hobbit } from '@/test/book-fixtures'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'
import { playTone } from '@/features/bulk-add/tones'

type IsbnLookupResult = components['schemas']['IsbnLookupResult']
type CreateCopiesBatchCommand = components['schemas']['CreateCopiesBatchCommand']

// The real tones need the Web Audio API, which jsdom lacks; record which tone was asked for instead.
vi.mock('@/features/bulk-add/tones', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/features/bulk-add/tones')>()),
  playTone: vi.fn(),
}))

/** A valid ISBN-13 for a made-up book number. */
function isbn(n: number): string {
  const body = `978${String(n).padStart(9, '0')}`
  let sum = 0
  for (let i = 0; i < 12; i++) sum += Number(body[i]) * (i % 2 === 0 ? 1 : 3)
  return body + String((10 - (sum % 10)) % 10)
}

const HOBBIT = '9780547928227'
const editionFor = (isbn13: string, title: string) => ({
  ...hobbit.edition,
  id: `0193a4d2-0000-7000-8000-${isbn13.slice(1)}`,
  isbn13,
  title,
})
const found = (isbn13: string, title: string, ownedCopies = 0): IsbnLookupResult => ({
  outcome: 'Found',
  isbn13,
  edition: editionFor(isbn13, title),
  ownedCopies,
  fromCatalog: true,
})
const notFound = (isbn13: string): IsbnLookupResult => ({
  outcome: 'NotFound',
  isbn13,
  edition: null,
  ownedCopies: 0,
  fromCatalog: false,
})

/** A fake lookup endpoint answering from `answers` (default: Found, titled by ISBN), counting calls. */
function lookupApi(answers: Record<string, IsbnLookupResult> = {}, wait = 0) {
  const calls: string[] = []
  let inFlight = 0
  let peak = 0
  const handler = http.post('*/api/lookup/isbn', async ({ request }) => {
    const { isbn: asked } = (await request.json()) as { isbn: string }
    calls.push(asked)
    inFlight += 1
    peak = Math.max(peak, inFlight)
    await delay(wait)
    inFlight -= 1
    return HttpResponse.json(answers[asked] ?? found(asked, `Book ${asked}`))
  })
  return { handler, calls, peak: () => peak }
}

async function scan(text: string) {
  // A HID scanner "types" quickly and presses Enter; userEvent.type does the same.
  await userEvent.type(screen.getByLabelText('Scan or type an ISBN'), `${text}{Enter}`)
}

const queue = () => screen.getByRole('list', { name: 'Queue' })
const row = (name: string) => within(queue()).getByRole('article', { name })

describe('BulkAddPage', () => {
  beforeEach(() => {
    vi.mocked(playTone).mockClear()
  })

  it('scans a book: the input stays focused, the row looks it up, and a success tone plays', async () => {
    server.use(signedInAs(member), lookupApi({ [HOBBIT]: found(HOBBIT, 'The Hobbit') }).handler)
    renderRoute('/books/bulk')

    const input = await screen.findByLabelText('Scan or type an ISBN')
    expect(input).toHaveFocus()
    await scan('978-0-547-92822-7')

    expect(input).toHaveValue('')
    expect(await within(queue()).findByRole('article', { name: 'The Hobbit' })).toHaveTextContent('Found')
    const lastScan = screen.getByRole('region', { name: 'Last scan' })
    expect(within(lastScan).getByText('The Hobbit')).toBeInTheDocument()
    await waitFor(() => expect(playTone).toHaveBeenCalledWith('success'))
    expect(screen.getByRole('button', { name: 'Save 1 book' })).toBeEnabled()
  })

  it('ignores a double trigger, counts a later rescan as a second copy, and accepts the 5-digit add-on', async () => {
    const api = lookupApi({ [HOBBIT]: found(HOBBIT, 'The Hobbit') })
    server.use(signedInAs(member), api.handler)
    const now = vi.spyOn(Date, 'now').mockReturnValue(10_000)
    renderRoute('/books/bulk')
    await screen.findByLabelText('Scan or type an ISBN')

    await scan('9780547928227')
    now.mockReturnValue(10_400)
    await scan('978054792822752499') // the same book with its price add-on, 0.4 s later
    expect(await within(row('The Hobbit')).findByText('1 copy')).toBeInTheDocument()

    now.mockReturnValue(15_000)
    await scan('9780547928227')
    expect(within(row('The Hobbit')).getByText('2 copies')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Save 2 books' })).toBeInTheDocument()
    expect(api.calls).toEqual([HOBBIT]) // one row, one lookup
    now.mockRestore()
  })

  it('does not save a book you already own unless you ask for another copy', async () => {
    server.use(signedInAs(member), lookupApi({ [HOBBIT]: found(HOBBIT, 'The Hobbit', 1) }).handler)
    renderRoute('/books/bulk')
    await screen.findByLabelText('Scan or type an ISBN')
    const user = userEvent.setup()

    await scan(HOBBIT)

    const owned = await within(queue()).findByRole('article', { name: 'The Hobbit' })
    expect(await within(owned).findByText('Already owned')).toBeInTheDocument()
    await waitFor(() => expect(playTone).toHaveBeenCalledWith('owned'))
    expect(screen.getByRole('button', { name: 'Save 0 books' })).toBeDisabled()

    await user.click(within(owned).getByRole('checkbox', { name: 'Add another copy (you have 1)' }))

    expect(screen.getByRole('button', { name: 'Save 1 book' })).toBeEnabled()
    expect(screen.getByLabelText('Scan or type an ISBN')).toHaveFocus() // back to scanning
  })

  it('rejects a grocery barcode and a bad check digit without looking them up', async () => {
    const api = lookupApi()
    server.use(signedInAs(member), api.handler)
    renderRoute('/books/bulk')
    await screen.findByLabelText('Scan or type an ISBN')

    await scan('4006381333931')
    await scan('9780547928228')

    const rows = within(queue()).getAllByRole('article')
    expect(rows).toHaveLength(2)
    expect(within(rows[1] as HTMLElement).getByText(/not a book ISBN/)).toBeInTheDocument()
    expect(within(rows[0] as HTMLElement).getByText(/check digit is wrong/)).toBeInTheDocument()
    expect(screen.getByText('Need attention').nextElementSibling).toHaveTextContent('2')
    await waitFor(() => expect(playTone).toHaveBeenCalledWith('problem'))
    expect(api.calls).toEqual([])
  })

  it('enters an unknown book by hand, which returns it to the queue as found', async () => {
    const unknown = isbn(1)
    const answers: Record<string, IsbnLookupResult> = { [unknown]: notFound(unknown) }
    let createdEdition: unknown = null
    server.use(
      signedInAs(member),
      lookupApi(answers).handler,
      http.post('*/api/editions', async ({ request }) => {
        createdEdition = await request.json()
        answers[unknown] = found(unknown, 'Grandmother’s Recipes')
        return HttpResponse.json(editionFor(unknown, 'Grandmother’s Recipes'), { status: 201 })
      }),
    )
    renderRoute('/books/bulk')
    await screen.findByLabelText('Scan or type an ISBN')
    const user = userEvent.setup()

    await scan(unknown)
    const missing = await within(queue()).findByRole('article', { name: unknown })
    expect(await within(missing).findByText('Not found')).toBeInTheDocument()
    await user.click(within(missing).getByRole('button', { name: 'Enter manually' }))

    const dialog = await screen.findByRole('dialog', { name: 'Enter the book' })
    await user.type(within(dialog).getByLabelText('Title'), 'Grandmother’s Recipes')
    await user.type(within(dialog).getByLabelText('Contributor 1'), 'Ada Baker')
    await user.click(within(dialog).getByRole('button', { name: 'Add to queue' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())

    expect(await within(queue()).findByRole('article', { name: 'Grandmother’s Recipes' })).toHaveTextContent(
      'Found',
    )
    expect(createdEdition).toMatchObject({ title: 'Grandmother’s Recipes', isbn: unknown })
    await waitFor(() => expect(screen.getByLabelText('Scan or type an ISBN')).toHaveFocus())
  })

  it('looks up a pasted list of ten, three at a time, showing progress and a result for each', async () => {
    const isbns = Array.from({ length: 10 }, (_, i) => isbn(i + 100))
    const api = lookupApi({ [isbns[3] ?? '']: notFound(isbns[3] ?? '') }, 20)
    server.use(signedInAs(member), api.handler)
    renderRoute('/books/bulk')
    await screen.findByLabelText('Scan or type an ISBN')
    const user = userEvent.setup()

    await user.click(screen.getByText('Paste a list'))
    await user.click(screen.getByLabelText('Paste ISBNs'))
    await user.paste(isbns.join('\n'))
    await user.click(screen.getByRole('button', { name: 'Add to queue' }))

    expect(within(queue()).getAllByRole('article')).toHaveLength(10)
    expect(within(queue()).getAllByText('Looking up…').length).toBeGreaterThan(0)
    await waitFor(() => expect(within(queue()).queryByText('Looking up…')).not.toBeInTheDocument())
    expect(within(queue()).getAllByText('Found')).toHaveLength(9)
    expect(within(queue()).getAllByText('Not found')).toHaveLength(1)
    expect(api.peak()).toBe(3)
    expect(screen.getByRole('button', { name: 'Save 9 books' })).toBeInTheDocument()
  })

  it('saves found books with the session defaults, keeping failed ones in the queue', async () => {
    const [a, b] = [isbn(201), isbn(202)]
    let sent: CreateCopiesBatchCommand | null = null
    server.use(
      signedInAs(member),
      lookupApi({ [a]: found(a, 'Alpha'), [b]: found(b, 'Beta') }).handler,
      http.post('*/api/copies/batch', async ({ request }) => {
        sent = (await request.json()) as CreateCopiesBatchCommand
        return HttpResponse.json({
          copiesCreated: 2,
          items: [
            {
              index: 0,
              editionId: sent.items[0]?.editionId,
              status: 'Failed',
              copyIds: [],
              errors: { editionId: ['This edition does not exist.'] },
            },
            {
              index: 1,
              editionId: sent.items[1]?.editionId,
              status: 'Created',
              copyIds: ['c1', 'c2'],
              errors: null,
            },
          ],
        })
      }),
    )
    renderRoute('/books/bulk')
    await screen.findByLabelText('Scan or type an ISBN')
    const user = userEvent.setup()

    await user.click(screen.getByText('Session defaults'))
    await user.type(screen.getByLabelText('Location'), 'Garage')
    await user.type(screen.getByLabelText('Tags'), 'Box 3{Enter}')
    await user.selectOptions(screen.getByLabelText('Condition'), 'Good')
    await scan(a)
    await scan(b)
    await user.click(await within(row('Alpha')).findByRole('button', { name: 'One copy more' }))
    expect(screen.getByLabelText('Scan or type an ISBN')).toHaveFocus()
    await user.click(await screen.findByRole('button', { name: 'Save 3 books' }))

    expect(await screen.findByText('Added 2 books', { exact: true })).toBeInTheDocument()
    expect(sent).toMatchObject({
      items: [
        { quantity: 1, copy: { location: 'Garage', tags: ['Box 3'], condition: 'Good' } },
        { quantity: 2, copy: { location: 'Garage', tags: ['Box 3'], condition: 'Good' } },
      ],
    })
    expect(within(queue()).getAllByRole('article')).toHaveLength(1)
    expect(within(row('Beta')).getByRole('alert')).toHaveTextContent(
      'Not saved: This edition does not exist.',
    )
  })

  it('restores the queue and defaults after a reload and looks the books up again', async () => {
    const api = lookupApi({ [HOBBIT]: found(HOBBIT, 'The Hobbit') })
    server.use(signedInAs(member), api.handler)
    const first = renderRoute('/books/bulk')
    await screen.findByLabelText('Scan or type an ISBN')
    const user = userEvent.setup()
    await user.click(screen.getByText('Session defaults'))
    await user.type(screen.getByLabelText('Location'), 'Attic')
    await scan(HOBBIT)
    await within(queue()).findByRole('article', { name: 'The Hobbit' })
    act(() => first.unmount())

    renderRoute('/books/bulk')

    const restored = await screen.findByRole('list', { name: 'Queue' })
    expect(await within(restored).findByRole('article', { name: 'The Hobbit' })).toHaveTextContent('Found')
    expect(screen.getByLabelText('Location')).toHaveValue('Attic')
    expect(api.calls).toEqual([HOBBIT, HOBBIT]) // a fresh page, a fresh lookup
    expect(
      within(screen.getByRole('region', { name: 'Last scan' })).getByText('Nothing scanned yet.'),
    ).toBeInTheDocument()
  })

  it('clears the session after confirming', async () => {
    server.use(signedInAs(member), lookupApi().handler)
    renderRoute('/books/bulk')
    await screen.findByLabelText('Scan or type an ISBN')
    const user = userEvent.setup()
    await scan(HOBBIT)

    await user.click(screen.getByRole('button', { name: 'Clear session' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Clear session' }))

    expect(await screen.findByText(/Scanned books appear here/)).toBeInTheDocument()
    await waitFor(() => expect(screen.getByLabelText('Scan or type an ISBN')).toHaveFocus())
  })
})
