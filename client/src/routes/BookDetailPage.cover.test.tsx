import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { member, signedInAs } from '@/test/auth-handlers'
import { copyDetail, hobbit } from '@/test/book-fixtures'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

const photoId = '0193a4d2-0000-4000-8000-0000000000aa'
const withPhoto = { ...hobbit, userCoverImageId: photoId }

/** A file to "choose" in the upload (Node's File class; see test/node-uploads.ts). */
function picture(name: string, type: string): File {
  return new File(['picture bytes'], name, { type })
}

describe('BookDetailPage: cover and your photo', () => {
  it("shows the edition's cover, or your photo instead when you added one", async () => {
    server.use(signedInAs(member), copyDetail(withPhoto))
    renderRoute(`/books/${hobbit.id}`)

    expect(await screen.findByRole('img', { name: 'Cover of The Hobbit' })).toHaveAttribute(
      'src',
      `/api/covers/${photoId}`,
    )
  })

  it('uploads a photo as multipart form data', async () => {
    let uploaded: { name: string; type: string } | null = null
    let detail = hobbit
    server.use(
      signedInAs(member),
      http.get(`*/api/copies/${hobbit.id}`, () => HttpResponse.json(detail)),
      http.post(`*/api/copies/${hobbit.id}/cover`, async ({ request }) => {
        const file = (await request.formData()).get('file')
        uploaded = file === null || typeof file === 'string' ? null : { name: file.name, type: file.type }
        detail = withPhoto
        return HttpResponse.json(withPhoto)
      }),
    )
    renderRoute(`/books/${hobbit.id}`)
    const user = userEvent.setup()

    await user.upload(
      await screen.findByLabelText('Photo of your copy'),
      picture('signed-page.jpg', 'image/jpeg'),
    )

    expect(await screen.findByText('Photo added', { exact: true })).toBeInTheDocument()
    expect(uploaded).toMatchObject({ name: 'signed-page.jpg', type: 'image/jpeg' })
    expect(await screen.findByRole('button', { name: 'Replace photo' })).toBeInTheDocument()
  })

  it('refuses other file types without uploading', async () => {
    let posted = false
    server.use(
      signedInAs(member),
      copyDetail(hobbit),
      http.post(`*/api/copies/${hobbit.id}/cover`, () => {
        posted = true
        return HttpResponse.json(withPhoto)
      }),
    )
    renderRoute(`/books/${hobbit.id}`)
    // applyAccept: false lets the test pick a file the picker's filter would hide, as a user could by
    // choosing "All files".
    const user = userEvent.setup({ applyAccept: false })

    await user.upload(
      await screen.findByLabelText('Photo of your copy'),
      picture('scan.pdf', 'application/pdf'),
    )

    expect(await screen.findByText('Use a JPEG, PNG or WebP picture', { exact: true })).toBeInTheDocument()
    expect(posted).toBe(false)
  })

  it('removes your photo after confirming', async () => {
    let removed = false
    server.use(
      signedInAs(member),
      http.get(`*/api/copies/${hobbit.id}`, () => HttpResponse.json(removed ? hobbit : withPhoto)),
      http.delete(`*/api/copies/${hobbit.id}/cover`, () => {
        removed = true
        return HttpResponse.json(hobbit)
      }),
    )
    renderRoute(`/books/${hobbit.id}`)
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Remove photo' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Remove photo' }))

    expect(await screen.findByText('Photo removed', { exact: true })).toBeInTheDocument()
    expect(removed).toBe(true)
    expect(await screen.findByRole('button', { name: 'Add your photo' })).toBeInTheDocument()
  })
})
