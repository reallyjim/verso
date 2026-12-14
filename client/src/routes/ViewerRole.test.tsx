import { screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { admin, member, signedInAs, viewer } from '@/test/auth-handlers'
import { copyDetail, copyList, hobbit, summaryAnswer, summaryData, summaryOf } from '@/test/book-fixtures'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

// Roles (docs/SPEC.md 7 and 12.4): a Viewer reads; every control that changes data is hidden and the pages
// that change data redirect to the library. The API refuses the same requests with 403.
describe('a Viewer', () => {
  it('sees the library without Add book, Export or the more menu', async () => {
    server.use(signedInAs(viewer), copyList([summaryOf(hobbit)]))
    renderRoute('/')

    expect(await screen.findByRole('link', { name: 'The Hobbit' })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Add book' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Export' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'More library actions' })).not.toBeInTheDocument()
  })

  it('has a sidebar with the reading pages only', async () => {
    server.use(signedInAs(viewer), copyList([]))
    renderRoute('/')

    await screen.findByRole('heading', { name: 'Library' })
    expect(screen.getByRole('link', { name: 'Summary' })).toBeInTheDocument()
    for (const name of ['Add book', 'Bulk add', 'Needs attention', 'Trash', 'Export']) {
      expect(screen.queryByRole('link', { name })).not.toBeInTheDocument()
    }
  })

  it('is told the library is empty, without an offer to add a book', async () => {
    server.use(signedInAs(viewer), copyList([]))
    renderRoute('/')

    expect(await screen.findByRole('heading', { name: 'No books yet' })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Add your first book' })).not.toBeInTheDocument()
  })

  it('sees a book’s details without Edit, Delete or the cover photo controls', async () => {
    server.use(signedInAs(viewer), copyDetail(hobbit))
    renderRoute(`/books/${hobbit.id}`)

    expect(await screen.findByRole('heading', { name: 'The Hobbit', level: 1 })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Delete' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /photo/i })).not.toBeInTheDocument()
  })

  it('sees the Summary page', async () => {
    server.use(signedInAs(viewer), summaryAnswer(summaryData))
    renderRoute('/summary')

    expect(await screen.findByRole('heading', { name: 'Summary' })).toBeInTheDocument()
  })

  it.each(['/books/new', '/books/bulk', `/books/${hobbit.id}/edit`, '/attention', '/trash', '/export'])(
    'is sent from %s to the library with a message',
    async (path) => {
      server.use(signedInAs(viewer), copyList([]))
      const { router } = renderRoute(path)

      expect(await screen.findByRole('heading', { name: 'Library' })).toBeInTheDocument()
      expect(router.state.location.pathname).toBe('/')
      expect(screen.getByText('View-only account')).toBeInTheDocument()
    },
  )

  it('does not see the admin pages', async () => {
    server.use(signedInAs(viewer))
    renderRoute('/admin/users')

    expect(await screen.findByRole('heading', { name: 'Admins only' })).toBeInTheDocument()
  })
})

describe('a Member', () => {
  it('sees the edit controls', async () => {
    server.use(signedInAs(member), copyList([summaryOf(hobbit)]))
    renderRoute('/')

    // Both the sidebar and the page header offer them.
    expect(await screen.findAllByRole('link', { name: 'Add book' })).not.toHaveLength(0)
    expect(screen.getAllByRole('link', { name: 'Export' })).not.toHaveLength(0)
    expect(screen.getByRole('link', { name: 'Needs attention' })).toHaveAttribute('href', '/attention')
    expect(screen.getByRole('link', { name: 'Trash' })).toHaveAttribute('href', '/trash')
  })

  it('can open the add page', async () => {
    server.use(signedInAs(member))
    const { router } = renderRoute('/books/new')

    expect(await screen.findByRole('heading', { name: /add a book/i })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/books/new')
  })
})

describe('an Admin', () => {
  it('can open the export page', async () => {
    server.use(signedInAs(admin))
    const { router } = renderRoute('/export')

    expect(await screen.findByRole('heading', { name: 'Export' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/export')
  })
})
