import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { components } from '@/api/generated/schema'
import { member, problem, signedInAs } from '@/test/auth-handlers'
import { copyDetail, hobbit } from '@/test/book-fixtures'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

type CreateCopyCommand = components['schemas']['CreateCopyCommand']

describe('NewBookPage', () => {
  it('adds a manually entered book and opens it', async () => {
    let sent: CreateCopyCommand | undefined
    server.use(
      signedInAs(member),
      http.post('*/api/copies', async ({ request }) => {
        sent = (await request.json()) as CreateCopyCommand
        return HttpResponse.json(hobbit, { status: 201 })
      }),
      copyDetail(hobbit),
    )
    const { router } = renderRoute('/books/new')
    const user = userEvent.setup()

    await user.type(await screen.findByLabelText('Title'), 'The Hobbit')
    await user.type(screen.getByLabelText('Contributor 1'), 'J. R. R. Tolkien')
    await user.type(screen.getByLabelText('ISBN'), '0-261-10221-4')
    await user.type(screen.getByLabelText('Year published'), '1937')
    await user.click(screen.getByRole('checkbox', { name: 'Signed' }))
    await user.type(screen.getByLabelText('Signature notes'), 'To Jim')
    await user.type(screen.getByLabelText('Tags'), 'Fantasy{Enter}Classics,')
    await user.click(screen.getByRole('button', { name: 'Add book' }))

    expect(await screen.findByRole('heading', { name: 'The Hobbit', level: 1 })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe(`/books/${hobbit.id}`)
    expect(screen.getByText('Book added')).toBeInTheDocument()
    expect(sent?.edition).toMatchObject({
      title: 'The Hobbit',
      authors: [{ name: 'J. R. R. Tolkien', role: 'Author' }],
      isbn: '0-261-10221-4',
      publicationYear: 1937,
    })
    expect(sent?.copy).toMatchObject({ isSigned: true, signedNotes: 'To Jim', tags: ['Fantasy', 'Classics'] })
  })

  it('shows the signature notes only for a signed copy', async () => {
    server.use(signedInAs(member))
    renderRoute('/books/new')
    const signed = await screen.findByRole('checkbox', { name: 'Signed' })

    expect(screen.queryByLabelText('Signature notes')).not.toBeInTheDocument()
    await userEvent.click(signed)
    expect(screen.getByLabelText('Signature notes')).toBeInTheDocument()
  })

  it('validates before sending anything', async () => {
    let posted = false
    server.use(
      signedInAs(member),
      http.post('*/api/copies', () => {
        posted = true
        return HttpResponse.json(hobbit, { status: 201 })
      }),
    )
    renderRoute('/books/new')

    await userEvent.click(await screen.findByRole('button', { name: 'Add book' }))

    expect(await screen.findByText('Enter the title.')).toBeInTheDocument()
    expect(screen.getByText(/Add at least one author/)).toBeInTheDocument()
    expect(screen.getByLabelText('Title')).toHaveAttribute('aria-invalid', 'true')
    expect(posted).toBe(false)
  })

  it('puts server validation errors next to the matching field', async () => {
    server.use(
      signedInAs(member),
      http.post('*/api/copies', () =>
        problem(400, {
          title: 'One or more validation errors occurred.',
          errors: { isbn: ['This is not a valid ISBN-10 or ISBN-13.'] },
        }),
      ),
    )
    renderRoute('/books/new')
    const user = userEvent.setup()

    await user.type(await screen.findByLabelText('Title'), 'Dune')
    await user.type(screen.getByLabelText('Contributor 1'), 'Frank Herbert')
    await user.type(screen.getByLabelText('ISBN'), '9780441013594')
    await user.click(screen.getByRole('button', { name: 'Add book' }))

    expect(await screen.findByText('This is not a valid ISBN-10 or ISBN-13.')).toBeInTheDocument()
    expect(screen.getByLabelText('ISBN')).toHaveAttribute('aria-invalid', 'true')
  })

  it('adds and removes contributors', async () => {
    server.use(signedInAs(member))
    renderRoute('/books/new')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Add contributor' }))
    expect(screen.getByLabelText('Contributor 2')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Remove contributor 1' }))
    expect(screen.queryByLabelText('Contributor 2')).not.toBeInTheDocument()

    await user.click(screen.getByRole('checkbox', { name: /Author unknown/ }))
    expect(screen.queryByLabelText('Contributor 1')).not.toBeInTheDocument()
  })
})
