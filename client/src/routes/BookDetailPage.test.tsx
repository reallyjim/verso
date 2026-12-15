import { fireEvent, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { admin, member, problem, signedInAs } from '@/test/auth-handlers'
import { copyDetail, hobbit } from '@/test/book-fixtures'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

describe('BookDetailPage', () => {
  it('shows the edition and copy details', async () => {
    server.use(signedInAs(member), copyDetail(hobbit))
    renderRoute(`/books/${hobbit.id}`)

    expect(await screen.findByRole('heading', { name: 'The Hobbit', level: 1 })).toBeInTheDocument()
    expect(screen.getByText('J. R. R. Tolkien')).toBeInTheDocument()
    // The signature is set in italics so it stands out from the rest of the page.
    expect(screen.getByText('To Jim, best wishes')).toHaveClass('italic')
    expect(screen.getByText('9780261102217')).toBeInTheDocument()
    expect(screen.getByText('Good')).toBeInTheDocument()
    expect(within(screen.getByRole('list', { name: 'Flags' })).getByText('Signed')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Edit' })).toHaveAttribute('href', `/books/${hobbit.id}/edit`)
  })

  it('offers admins a History link to the activity log for this book, and nobody else', async () => {
    server.use(signedInAs(admin), copyDetail(hobbit))
    const { unmount } = renderRoute(`/books/${hobbit.id}`)

    expect(await screen.findByRole('link', { name: 'History' })).toHaveAttribute(
      'href',
      `/admin/activity?entityId=${hobbit.id}`,
    )
    unmount()

    server.use(signedInAs(member), copyDetail(hobbit))
    renderRoute(`/books/${hobbit.id}`)
    await screen.findByRole('heading', { name: 'The Hobbit', level: 1 })
    expect(screen.queryByRole('link', { name: 'History' })).not.toBeInTheDocument()
  })

  it('asks before deleting, then deletes and returns to the library', async () => {
    let deleted = false
    server.use(
      signedInAs(member),
      copyDetail(hobbit),
      http.delete(`*/api/copies/${hobbit.id}`, () => {
        deleted = true
        return new HttpResponse(null, { status: 204 })
      }),
    )
    const { router } = renderRoute(`/books/${hobbit.id}`)
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Delete' }))
    const dialog = await screen.findByRole('alertdialog', { name: 'Delete this book?' })
    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    expect(deleted).toBe(false)

    await user.click(screen.getByRole('button', { name: 'Delete' }))
    await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Delete' }))

    expect(await screen.findByRole('heading', { name: 'Library' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/')
    expect(deleted).toBe(true)
    expect(screen.getByText('Book deleted')).toBeInTheDocument()
  })

  it('offers Undo on the "deleted" toast, which restores the book', async () => {
    const restored: string[] = []
    server.use(
      signedInAs(member),
      copyDetail(hobbit),
      http.delete(`*/api/copies/${hobbit.id}`, () => new HttpResponse(null, { status: 204 })),
      http.post(`*/api/trash/${hobbit.id}/restore`, () => {
        restored.push(hobbit.id)
        return HttpResponse.json(hobbit)
      }),
    )
    renderRoute(`/books/${hobbit.id}`)
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Delete' }))
    await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Delete' }))
    expect(await screen.findByText('Book deleted')).toBeInTheDocument()
    // fireEvent, not userEvent: Radix's toast swipe handling needs pointer APIs that jsdom lacks.
    fireEvent.click(screen.getByRole('button', { name: 'Undo' }))

    expect(await screen.findByText('Book restored')).toBeInTheDocument()
    expect(restored).toEqual([hobbit.id])
  })

  it('says so when Undo comes too late', async () => {
    server.use(
      signedInAs(member),
      copyDetail(hobbit),
      http.delete(`*/api/copies/${hobbit.id}`, () => new HttpResponse(null, { status: 204 })),
      http.post(`*/api/trash/${hobbit.id}/restore`, () =>
        problem(404, { title: 'This book is not in the Trash.' }),
      ),
    )
    renderRoute(`/books/${hobbit.id}`)
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Delete' }))
    await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Delete' }))
    await screen.findByText('Book deleted')
    // fireEvent, not userEvent: Radix's toast swipe handling needs pointer APIs that jsdom lacks.
    fireEvent.click(screen.getByRole('button', { name: 'Undo' }))

    expect(await screen.findByText('Could not restore the book')).toBeInTheDocument()
  })

  it('says so when the book does not exist', async () => {
    server.use(
      signedInAs(member),
      http.get(`*/api/copies/${hobbit.id}`, () =>
        problem(404, { title: 'Not found.', detail: 'Book not found.' }),
      ),
    )
    renderRoute(`/books/${hobbit.id}`)

    expect(await screen.findByRole('heading', { name: 'Book not found' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back to the library' })).toHaveAttribute('href', '/')
  })
})
