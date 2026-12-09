import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { components } from '@/api/generated/schema'
import { member, signedInAs } from '@/test/auth-handlers'
import { copyDetail, hobbit, hobbitLookup, lookupAnswers } from '@/test/book-fixtures'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

type CreateCopyCommand = components['schemas']['CreateCopyCommand']

async function lookUp(isbn: string) {
  const user = userEvent.setup()
  await user.type(await screen.findByLabelText('Look up by ISBN'), isbn)
  await user.click(screen.getByRole('button', { name: 'Look up' }))
  return user
}

describe('NewBookPage: add by ISBN', () => {
  it('looks up an ISBN, shows a preview with marked fields, and adds a copy of that edition', async () => {
    const asked: string[] = []
    let sent: CreateCopyCommand | undefined
    server.use(
      signedInAs(member),
      lookupAnswers({}, asked),
      http.post('*/api/copies', async ({ request }) => {
        sent = (await request.json()) as CreateCopyCommand
        return HttpResponse.json(hobbit, { status: 201 })
      }),
      copyDetail(hobbit),
    )
    const { router } = renderRoute('/books/new')

    const user = await lookUp('0-261-10221-4')

    const preview = await screen.findByRole('region', { name: /The Hobbit/ })
    expect(within(preview).getByText('From Open Library')).toBeInTheDocument()
    expect(within(preview).getByText('J. R. R. Tolkien')).toBeInTheDocument()
    expect(asked).toEqual(['9780261102217']) // normalized before asking
    expect(router.state.location.search).toBe('?isbn=9780261102217')
    expect(screen.getByLabelText('Title')).toHaveValue('The Hobbit')
    expect(screen.getByLabelText('Title')).toHaveAccessibleDescription('Filled from Open Library.')

    await user.click(screen.getByRole('button', { name: 'Add book' }))

    expect(await screen.findByRole('heading', { name: 'The Hobbit', level: 1 })).toBeInTheDocument()
    expect(sent).toMatchObject({
      editionId: hobbit.edition.id,
      editionVersion: hobbit.edition.version,
      edition: null,
    })
  })

  it('sends corrections to the looked-up edition along with the copy', async () => {
    let sent: CreateCopyCommand | undefined
    server.use(
      signedInAs(member),
      lookupAnswers({}),
      http.post('*/api/copies', async ({ request }) => {
        sent = (await request.json()) as CreateCopyCommand
        return HttpResponse.json(hobbit, { status: 201 })
      }),
      copyDetail(hobbit),
    )
    renderRoute('/books/new?isbn=9780261102217')
    const user = userEvent.setup()

    const title = await screen.findByLabelText('Title')
    await user.clear(title)
    await user.type(title, 'The Hobbit (Anniversary)')
    await user.click(screen.getByRole('button', { name: 'Add book' }))

    await screen.findByText('Book added')
    expect(sent?.editionId).toBe(hobbit.edition.id)
    expect(sent?.edition).toMatchObject({ title: 'The Hobbit (Anniversary)' })
  })

  it('warns when the library already owns the edition but still allows another copy', async () => {
    server.use(signedInAs(member), lookupAnswers({ ownedCopies: 2, fromCatalog: true }))
    renderRoute('/books/new?isbn=9780261102217')

    expect(await screen.findByText('You already own this edition')).toBeInTheDocument()
    expect(screen.getByText(/has 2 copies of it/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Add another copy' })).toBeEnabled()
  })

  it('opens the manual form with the ISBN filled in when nothing is found', async () => {
    server.use(signedInAs(member), lookupAnswers({ outcome: 'NotFound', edition: null }))
    renderRoute('/books/new')

    await lookUp('9798999999993')

    expect(await screen.findByText('No book found for ISBN 9798999999993')).toBeInTheDocument()
    expect(screen.getByLabelText('ISBN')).toHaveValue('9798999999993')
    expect(screen.getByLabelText('Title')).toHaveValue('')
  })

  it('never blocks manual entry when the book database is unreachable, and can try again', async () => {
    let calls = 0
    server.use(
      signedInAs(member),
      http.post('*/api/lookup/isbn', () => {
        calls++
        return HttpResponse.json(
          calls === 1 ? { ...hobbitLookup, outcome: 'ProviderUnavailable', edition: null } : hobbitLookup,
        )
      }),
    )
    renderRoute('/books/new?isbn=9780261102217')

    expect(await screen.findByText('Couldn’t reach the book database')).toBeInTheDocument()
    expect(screen.getByLabelText('ISBN')).toHaveValue('9780261102217')

    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByText('From Open Library')).toBeInTheDocument()
  })

  it('checks the ISBN before asking the server', async () => {
    const asked: string[] = []
    server.use(signedInAs(member), lookupAnswers({}, asked))
    renderRoute('/books/new')

    await lookUp('4006381333931')

    expect(await screen.findByText(/not a book ISBN/)).toBeInTheDocument()
    expect(screen.getByLabelText('Look up by ISBN')).toHaveAttribute('aria-invalid', 'true')
    expect(asked).toEqual([])
  })

  it('shows the placeholder in the preview while the cover is looked up, then the cover (docs/SPEC.md 10.3)', async () => {
    let answers = 0
    server.use(
      signedInAs(member),
      http.post('*/api/lookup/isbn', () => {
        answers += 1
        const edition =
          answers === 1
            ? {
                ...hobbitLookup.edition,
                coverImageId: null,
                coverStatus: 'Pending' as const,
                coverSource: null,
              }
            : hobbitLookup.edition
        return HttpResponse.json({ ...hobbitLookup, edition })
      }),
    )
    renderRoute('/books/new?isbn=9780261102217')

    const preview = await screen.findByRole('region', { name: /The Hobbit/ })
    expect(within(preview).queryByRole('img')).not.toBeInTheDocument() // the placeholder, which screen readers skip
    expect(
      await within(preview).findByRole('img', { name: 'Cover of The Hobbit' }, { timeout: 5000 }),
    ).toBeInTheDocument()
    expect(answers).toBe(2)
  }, 10_000)
})
