import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it, vi } from 'vitest'
import type { components } from '@/api/generated/schema'
import { member, problem, signedInAs } from '@/test/auth-handlers'
import { copyDetail, hobbit } from '@/test/book-fixtures'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

type UpdateCopyCommand = components['schemas']['UpdateCopyCommand']

function acceptUpdates(onUpdate: (body: UpdateCopyCommand) => void) {
  return http.put(`*/api/copies/${hobbit.id}`, async ({ request }) => {
    const body = (await request.json()) as UpdateCopyCommand
    onUpdate(body)
    return HttpResponse.json({ ...hobbit, version: hobbit.version + 1, location: body.copy.location ?? null })
  })
}

describe('EditBookPage', () => {
  it('starts from the saved book and sends only copy changes when the edition is untouched', async () => {
    let sent: UpdateCopyCommand | undefined
    server.use(
      signedInAs(member),
      copyDetail(hobbit),
      acceptUpdates((body) => (sent = body)),
    )
    const { router } = renderRoute(`/books/${hobbit.id}/edit`)
    const user = userEvent.setup()

    const location = await screen.findByLabelText('Location')
    expect(screen.getByLabelText('Title')).toHaveValue('The Hobbit')
    expect(screen.getByLabelText('Signature notes')).toHaveValue('To Jim, best wishes')
    await user.clear(location)
    await user.type(location, 'Attic')
    await user.click(screen.getByRole('button', { name: 'Save changes' }))

    expect(await screen.findByText('Changes saved')).toBeInTheDocument()
    expect(router.state.location.pathname).toBe(`/books/${hobbit.id}`)
    expect(sent).toMatchObject({ version: 41, edition: null, editionVersion: null })
    expect(sent?.copy).toMatchObject({ location: 'Attic', isSigned: true, tags: ['Classics', 'Fantasy'] })
  })

  it('sends the edition with its version when an edition field changed', async () => {
    let sent: UpdateCopyCommand | undefined
    server.use(
      signedInAs(member),
      copyDetail(hobbit),
      acceptUpdates((body) => (sent = body)),
    )
    renderRoute(`/books/${hobbit.id}/edit`)
    const user = userEvent.setup()

    await user.type(await screen.findByLabelText('Edition'), 'Anniversary edition')
    await user.click(screen.getByRole('button', { name: 'Save changes' }))

    expect(await screen.findByText('Changes saved')).toBeInTheDocument()
    expect(sent).toMatchObject({ version: 41, editionVersion: 17 })
    expect(sent?.edition).toMatchObject({ title: 'The Hobbit', editionStatement: 'Anniversary edition' })
  })

  it('offers to reload when someone else changed the book first', async () => {
    let version = hobbit.version
    server.use(
      signedInAs(member),
      http.get(`*/api/copies/${hobbit.id}`, () =>
        HttpResponse.json({ ...hobbit, version, location: version > 41 ? 'Hall' : 'Study' }),
      ),
      http.put(`*/api/copies/${hobbit.id}`, () => problem(409, { title: 'Changed by someone else.' })),
    )
    renderRoute(`/books/${hobbit.id}/edit`)
    const user = userEvent.setup()

    await user.type(await screen.findByLabelText('Location'), ' shelf 2')
    version = 42 // the other change lands on the server
    await user.click(screen.getByRole('button', { name: 'Save changes' }))

    expect(await screen.findByText('This book was changed somewhere else')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Reload latest' }))

    expect(await screen.findByDisplayValue('Hall')).toBeInTheDocument()
    expect(screen.queryByText('This book was changed somewhere else')).not.toBeInTheDocument()
  })

  it('offers to look for a missing cover again, without saving the form', async () => {
    let refreshed = false
    let saved = false
    server.use(
      signedInAs(member),
      copyDetail({
        ...hobbit,
        edition: { ...hobbit.edition, coverImageId: null, coverStatus: 'NotFound', coverSource: null },
      }),
      http.put(`*/api/copies/${hobbit.id}`, () => {
        saved = true
        return HttpResponse.json(hobbit)
      }),
      http.post(`*/api/editions/${hobbit.edition.id}/cover/refresh`, () => {
        refreshed = true
        return HttpResponse.json({ ...hobbit.edition, coverStatus: 'Pending', coverSource: null })
      }),
    )
    renderRoute(`/books/${hobbit.id}/edit`)
    const user = userEvent.setup()

    expect(await screen.findByText('No cover found.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Refresh cover' }))

    await vi.waitFor(() => {
      expect(refreshed).toBe(true)
    })
    expect(saved).toBe(false)
  })
})
