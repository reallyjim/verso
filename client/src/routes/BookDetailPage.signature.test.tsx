import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { member, signedInAs, viewer } from '@/test/auth-handlers'
import { copyDetail, hobbit } from '@/test/book-fixtures'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

const imageId = '0193a4d2-0000-4000-8000-0000000000bb'
const withImage = { ...hobbit, signatureImageId: imageId }
const notSigned = { ...hobbit, isSigned: false, signedNotes: null }

/** A file to "choose" in the upload (Node's File class; see test/node-uploads.ts). */
function picture(name: string, type: string): File {
  return new File(['picture bytes'], name, { type })
}

describe('BookDetailPage: the signature image', () => {
  it('shows the signature page of a signed book, to a Viewer too, without any controls', async () => {
    server.use(signedInAs(viewer), copyDetail(withImage))
    renderRoute(`/books/${hobbit.id}`)

    expect(await screen.findByRole('img', { name: 'Signature page of The Hobbit' })).toHaveAttribute(
      'src',
      `/api/covers/${imageId}`,
    )
    expect(screen.getByText('To Jim, best wishes')).toBeInTheDocument()
    expect(screen.queryByLabelText('Picture of the signature page')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /signature image/i })).not.toBeInTheDocument()
  })

  it('opens the picture larger and closes it again', async () => {
    server.use(signedInAs(member), copyDetail(withImage))
    renderRoute(`/books/${hobbit.id}`)
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'View larger signature page of The Hobbit' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByRole('img', { name: 'Signature page of The Hobbit' })).toBeInTheDocument()

    await user.click(within(dialog).getByRole('button', { name: 'Close signature page' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('shows nothing for a book that is not signed', async () => {
    server.use(signedInAs(member), copyDetail(notSigned))
    renderRoute(`/books/${hobbit.id}`)

    expect(await screen.findByRole('heading', { name: 'The Hobbit' })).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Signature' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Add signature image' })).not.toBeInTheDocument()
  })

  it('uploads the picture as multipart form data', async () => {
    let uploaded: { name: string; type: string } | null = null
    let detail = hobbit
    server.use(
      signedInAs(member),
      http.get(`*/api/copies/${hobbit.id}`, () => HttpResponse.json(detail)),
      http.post(`*/api/copies/${hobbit.id}/signature-image`, async ({ request }) => {
        const file = (await request.formData()).get('file')
        uploaded = file === null || typeof file === 'string' ? null : { name: file.name, type: file.type }
        detail = withImage
        return HttpResponse.json(withImage)
      }),
    )
    renderRoute(`/books/${hobbit.id}`)
    const user = userEvent.setup()

    await user.upload(
      await screen.findByLabelText('Picture of the signature page'),
      picture('signature.jpg', 'image/jpeg'),
    )

    expect(await screen.findByText('Signature image added', { exact: true })).toBeInTheDocument()
    expect(uploaded).toMatchObject({ name: 'signature.jpg', type: 'image/jpeg' })
    expect(await screen.findByRole('button', { name: 'Replace signature image' })).toBeInTheDocument()
    expect(await screen.findByRole('img', { name: 'Signature page of The Hobbit' })).toBeInTheDocument()
  })

  it('refuses other file types without uploading', async () => {
    let posted = false
    server.use(
      signedInAs(member),
      copyDetail(hobbit),
      http.post(`*/api/copies/${hobbit.id}/signature-image`, () => {
        posted = true
        return HttpResponse.json(withImage)
      }),
    )
    renderRoute(`/books/${hobbit.id}`)
    // applyAccept: false lets the test pick a file the picker's filter would hide.
    const user = userEvent.setup({ applyAccept: false })

    await user.upload(
      await screen.findByLabelText('Picture of the signature page'),
      picture('scan.pdf', 'application/pdf'),
    )

    expect(await screen.findByText('Use a JPEG, PNG or WebP picture', { exact: true })).toBeInTheDocument()
    expect(posted).toBe(false)
  })

  it("shows the server's reason when the upload is refused", async () => {
    server.use(
      signedInAs(member),
      copyDetail(hobbit),
      http.post(`*/api/copies/${hobbit.id}/signature-image`, () =>
        HttpResponse.json(
          { title: 'Validation failed', status: 400, errors: { file: ['That file is not a picture.'] } },
          { status: 400 },
        ),
      ),
    )
    renderRoute(`/books/${hobbit.id}`)
    const user = userEvent.setup()

    await user.upload(
      await screen.findByLabelText('Picture of the signature page'),
      picture('signature.jpg', 'image/jpeg'),
    )

    expect(await screen.findByText('Could not upload the signature image')).toBeInTheDocument()
  })

  it('removes the picture after confirming, and keeps the signed notes', async () => {
    let removed = false
    server.use(
      signedInAs(member),
      http.get(`*/api/copies/${hobbit.id}`, () => HttpResponse.json(removed ? hobbit : withImage)),
      http.delete(`*/api/copies/${hobbit.id}/signature-image`, () => {
        removed = true
        return HttpResponse.json(hobbit)
      }),
    )
    renderRoute(`/books/${hobbit.id}`)
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'Remove signature image' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Remove image' }))

    expect(await screen.findByText('Signature image removed', { exact: true })).toBeInTheDocument()
    expect(removed).toBe(true)
    expect(await screen.findByRole('button', { name: 'Add signature image' })).toBeInTheDocument()
    expect(screen.getByText('To Jim, best wishes')).toBeInTheDocument()
  })
})
