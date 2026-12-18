import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { components } from '@/api/generated/schema'
import { admin, member, problem, signedInAs } from '@/test/auth-handlers'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

type TagSummary = components['schemas']['TagSummary']

const initial: TagSummary[] = [
  { id: 'tag-classics', name: 'Classics', books: 7 },
  { id: 'tag-scifi', name: 'scifi', books: 2 },
  { id: 'tag-sci-fi', name: 'Sci-Fi', books: 3 },
  { id: 'tag-unused', name: 'Unused', books: 0 },
]

/** A fake tag API that keeps its own list, so the page's refetch after a change shows the result. */
function tagsApi() {
  let tags = initial.map((t) => ({ ...t }))
  const calls = { merged: [] as { id: string; targetId: string }[], deleted: [] as string[] }
  return {
    calls,
    handlers: [
      http.get('*/api/admin/tags', () => HttpResponse.json(tags)),
      http.put('*/api/admin/tags/:id', async ({ params, request }) => {
        const { name } = (await request.json()) as { name: string }
        const tag = tags.find((t) => t.id === params.id)
        if (!tag) return problem(404, { title: 'Not found.' })
        if (tags.some((t) => t.id !== tag.id && t.name.toLowerCase() === name.toLowerCase()))
          return problem(400, {
            title: 'Validation failed',
            errors: { name: ['A tag with this name already exists. Merge the two tags instead.'] },
          })
        tag.name = name
        return HttpResponse.json(tag)
      }),
      http.post('*/api/admin/tags/:id/merge', async ({ params, request }) => {
        const { targetId } = (await request.json()) as { targetId: string }
        const source = tags.find((t) => t.id === params.id)
        const target = tags.find((t) => t.id === targetId)
        if (!source || !target) return problem(404, { title: 'Not found.' })
        calls.merged.push({ id: source.id, targetId })
        target.books += source.books
        tags = tags.filter((t) => t.id !== source.id)
        return HttpResponse.json(target)
      }),
      http.delete('*/api/admin/tags/:id', ({ params }) => {
        calls.deleted.push(String(params.id))
        tags = tags.filter((t) => t.id !== params.id)
        return new HttpResponse(null, { status: 204 })
      }),
    ],
  }
}

describe('AdminTagsPage', () => {
  it('lists the tags with their book counts, each linking to its books', async () => {
    server.use(signedInAs(admin), ...tagsApi().handlers)
    renderRoute('/admin/tags')

    const table = await screen.findByRole('table', { name: 'Tags' })
    const rows = within(table).getAllByRole('row').slice(1)
    expect(rows.map((r) => within(r).getAllByRole('cell')[0]?.textContent)).toEqual([
      'Classics',
      'Sci-Fi',
      'scifi',
      'Unused',
    ])
    expect(within(table).getByText('7 books')).toBeInTheDocument()
    expect(within(table).getByText('0 books')).toBeInTheDocument()
    expect(within(table).getByRole('link', { name: 'Sci-Fi' })).toHaveAttribute('href', '/?tag=Sci-Fi')
  })

  it('searches and sorts, and keeps both in the URL', async () => {
    server.use(signedInAs(admin), ...tagsApi().handlers)
    renderRoute('/admin/tags?q=sci&sort=most')

    const table = await screen.findByRole('table', { name: 'Tags' })
    expect(
      within(table)
        .getAllByRole('row')
        .slice(1)
        .map((r) => within(r).getAllByRole('cell')[0]?.textContent),
    ).toEqual(['Sci-Fi', 'scifi'])
    expect(screen.getByLabelText('Search tags')).toHaveValue('sci')
    expect(screen.getByLabelText('Sort by')).toHaveValue('most')
  })

  it('says so when nothing matches the search', async () => {
    server.use(signedInAs(admin), ...tagsApi().handlers)
    renderRoute('/admin/tags?q=zzz')

    expect(await screen.findByText('No tags match “zzz”.')).toBeInTheDocument()
  })

  it('renames a tag, showing the server’s message for a name another tag has', async () => {
    server.use(signedInAs(admin), ...tagsApi().handlers)
    renderRoute('/admin/tags')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Rename Unused' }))
    const form = screen.getByRole('form', { name: 'Rename Unused' })
    expect(within(form).getByLabelText('New name')).toHaveValue('Unused')

    await user.clear(within(form).getByLabelText('New name'))
    await user.type(within(form).getByLabelText('New name'), 'classics')
    await user.click(within(form).getByRole('button', { name: 'Save' }))
    expect(await screen.findByText(/A tag with this name already exists/)).toBeInTheDocument()

    await user.clear(within(form).getByLabelText('New name'))
    await user.type(within(form).getByLabelText('New name'), 'Poetry')
    await user.click(within(form).getByRole('button', { name: 'Save' }))
    expect(await screen.findByText('Tag renamed')).toBeInTheDocument()
    expect(await screen.findByRole('button', { name: 'Rename Poetry' })).toBeInTheDocument()
    expect(screen.queryByRole('form', { name: /^Rename/ })).not.toBeInTheDocument()
  })

  it('lets you cancel a rename', async () => {
    server.use(signedInAs(admin), ...tagsApi().handlers)
    renderRoute('/admin/tags')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Rename Unused' }))
    await user.click(screen.getByRole('button', { name: 'Cancel' }))

    expect(screen.queryByRole('form', { name: 'Rename Unused' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Rename Unused' })).toBeInTheDocument()
  })

  it('merges a tag into another after choosing which', async () => {
    const api = tagsApi()
    server.use(signedInAs(admin), ...api.handlers)
    renderRoute('/admin/tags')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Merge scifi' }))
    const dialog = await screen.findByRole('dialog')
    const confirm = within(dialog).getByRole('button', { name: 'Merge tags' })
    expect(confirm).toBeDisabled()
    expect(within(dialog).queryByRole('option', { name: /^scifi/ })).not.toBeInTheDocument()

    await user.selectOptions(within(dialog).getByLabelText('Merge into'), 'tag-sci-fi')
    await user.click(confirm)

    expect(await screen.findByText('Tags merged')).toBeInTheDocument()
    expect(api.calls.merged).toEqual([{ id: 'tag-scifi', targetId: 'tag-sci-fi' }])
    expect(await screen.findByText('5 books')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Merge scifi' })).not.toBeInTheDocument()
  })

  it('deletes a tag only after confirming, and says how many books lose it', async () => {
    const api = tagsApi()
    server.use(signedInAs(admin), ...api.handlers)
    renderRoute('/admin/tags')
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Delete Classics' }))
    const dialog = await screen.findByRole('alertdialog')
    expect(within(dialog).getByText(/taken off 7 books/)).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    expect(api.calls.deleted).toEqual([])

    await user.click(screen.getByRole('button', { name: 'Delete Classics' }))
    await user.click(
      within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Delete tag' }),
    )

    expect(await screen.findByText('Tag deleted')).toBeInTheDocument()
    expect(api.calls.deleted).toEqual(['tag-classics'])
    expect(screen.queryByRole('button', { name: 'Delete Classics' })).not.toBeInTheDocument()
  })

  it('says so when there are no tags yet', async () => {
    server.use(
      signedInAs(admin),
      http.get('*/api/admin/tags', () => HttpResponse.json([])),
    )
    renderRoute('/admin/tags')
    expect(await screen.findByText(/There are no tags yet/)).toBeInTheDocument()
  })

  it('is for admins only', async () => {
    server.use(signedInAs(member), ...tagsApi().handlers)
    renderRoute('/admin/tags')

    expect(await screen.findByRole('heading', { name: 'Admins only' })).toBeInTheDocument()
    expect(screen.queryByRole('table', { name: 'Tags' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Tags' })).not.toBeInTheDocument()
  })
})
