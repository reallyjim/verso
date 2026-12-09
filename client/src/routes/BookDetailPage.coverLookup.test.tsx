import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import type { components } from '@/api/generated/schema'
import { member, signedInAs } from '@/test/auth-handlers'
import { copyDetail, hobbit } from '@/test/book-fixtures'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

type Copy = components['schemas']['CopyDto']

const withEdition = (changes: Partial<Copy['edition']>): Copy => ({
  ...hobbit,
  edition: { ...hobbit.edition, ...changes },
})
const borrowed = withEdition({ coverSource: 'OtherEdition' })
const none = withEdition({ coverImageId: null, coverStatus: 'NotFound', coverSource: null })

describe('BookDetailPage: where the cover came from (docs/SPEC.md 10.6)', () => {
  it('names the source of the cover, with no refresh when it is a good one', async () => {
    server.use(signedInAs(member), copyDetail(hobbit))
    renderRoute(`/books/${hobbit.id}`)

    expect(await screen.findByText('Cover: Open Library')).toBeInTheDocument()
    expect(screen.queryByText('Cover from another edition')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Refresh cover' })).not.toBeInTheDocument()
  })

  it('labels a cover from another edition and offers to refresh it', async () => {
    server.use(signedInAs(member), copyDetail(borrowed))
    renderRoute(`/books/${hobbit.id}`)

    expect(await screen.findByText('Cover from another edition')).toBeInTheDocument()
    expect(screen.getByText('Cover: another edition')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Refresh cover' })).toBeInTheDocument()
  })

  it('says so when no cover was found, shows the placeholder, and offers to look again', async () => {
    server.use(signedInAs(member), copyDetail(none))
    renderRoute(`/books/${hobbit.id}`)

    expect(await screen.findByText('No cover found.')).toBeInTheDocument()
    expect(screen.queryByRole('img', { name: /Cover of/ })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Refresh cover' })).toBeInTheDocument()
  })

  it('shows your photo as the cover, with nothing to refresh', async () => {
    server.use(
      signedInAs(member),
      copyDetail({ ...borrowed, userCoverImageId: '0193a4d2-0000-4000-8000-0000000000aa' }),
    )
    renderRoute(`/books/${hobbit.id}`)

    expect(await screen.findByText('Cover: your photo')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Refresh cover' })).not.toBeInTheDocument()
  })

  it('refreshes the cover and swaps the new one in when the page asks again', async () => {
    let state: 'before' | 'pending' | 'found' = 'before'
    let detailRequests = 0
    server.use(
      signedInAs(member),
      http.get(`*/api/copies/${hobbit.id}`, () => {
        detailRequests += 1
        if (state === 'pending' && detailRequests > 2) state = 'found' // the worker finished
        return HttpResponse.json(
          state === 'before'
            ? borrowed
            : state === 'pending'
              ? withEdition({ coverStatus: 'Pending', coverSource: 'OtherEdition' })
              : withEdition({
                  coverImageId: '0193a4d2-0000-4000-8000-0000000000f2',
                  coverSource: 'OpenLibraryCoverId',
                }),
        )
      }),
      http.post(`*/api/editions/${hobbit.edition.id}/cover/refresh`, () => {
        state = 'pending'
        return HttpResponse.json({ ...hobbit.edition, coverStatus: 'Pending', coverSource: 'OtherEdition' })
      }),
    )
    renderRoute(`/books/${hobbit.id}`)
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Refresh cover' }))

    expect(await screen.findByText('Looking for a cover…')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Refresh cover' })).not.toBeInTheDocument()
    // Pending, so the detail query asks again every 2 seconds, and the answer swaps the cover in.
    expect(await screen.findByText('Cover: Open Library', {}, { timeout: 5000 })).toBeInTheDocument()
    expect(screen.getByRole('img', { name: 'Cover of The Hobbit' })).toHaveAttribute(
      'src',
      '/api/covers/0193a4d2-0000-4000-8000-0000000000f2',
    )
    expect(screen.queryByText('Cover from another edition')).not.toBeInTheDocument()
  }, 10_000)
})
