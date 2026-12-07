import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { member, problem, signedOut } from '@/test/auth-handlers'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

async function fillAndSubmit(email: string, password: string) {
  const user = userEvent.setup()
  const submit = await screen.findByRole('button', { name: 'Sign in' }) // waits for the lazy page to load
  if (email) await user.type(screen.getByLabelText('Email'), email)
  if (password) await user.type(screen.getByLabelText('Password'), password)
  await user.click(submit)
}

describe('LoginPage', () => {
  it('signs in and returns to the page the user was going to', async () => {
    let sent: { body: unknown; xsrf: string | null } | undefined
    server.use(
      signedOut(),
      http.post('*/api/auth/login', async ({ request }) => {
        sent = { body: await request.json(), xsrf: request.headers.get('X-XSRF-TOKEN') }
        return HttpResponse.json(member)
      }),
    )
    const { router } = renderRoute('/login?returnTo=%2Fno%2Fsuch%2Fpage')

    await fillAndSubmit(member.email, 'correct horse battery')

    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/no/such/page')
    expect(sent).toEqual({
      body: { email: member.email, password: 'correct horse battery' },
      // The signed-out /me (401) dropped the old token, so the client fetched a fresh one.
      xsrf: 'fresh-xsrf-token',
    })
  })

  it('validates the fields before sending anything', async () => {
    let posted = false
    server.use(
      signedOut(),
      http.post('*/api/auth/login', () => {
        posted = true
        return HttpResponse.json(member)
      }),
    )
    renderRoute('/login')

    await fillAndSubmit('', '')

    expect(await screen.findByText('Enter a valid email address.')).toBeInTheDocument()
    expect(screen.getByText('Enter your password.')).toBeInTheDocument()
    expect(screen.getByLabelText('Email')).toHaveAttribute('aria-invalid', 'true')
    expect(posted).toBe(false)
  })

  it('shows the server message for wrong credentials and stays on the page', async () => {
    server.use(
      signedOut(),
      http.post('*/api/auth/login', () => problem(401, { title: 'Invalid email or password.' })),
    )
    const { router } = renderRoute('/login')

    await fillAndSubmit(member.email, 'wrong password')

    expect(await screen.findByRole('alert')).toHaveTextContent('Invalid email or password.')
    expect(router.state.location.pathname).toBe('/login')
  })

  it('puts server validation errors next to the matching field', async () => {
    server.use(
      signedOut(),
      http.post('*/api/auth/login', () =>
        problem(400, {
          title: 'One or more validation errors occurred.',
          errors: { email: ['This field is required.'] },
        }),
      ),
    )
    renderRoute('/login')

    await fillAndSubmit(member.email, 'whatever password')

    expect(await screen.findByText('This field is required.')).toBeInTheDocument()
    expect(screen.getByLabelText('Email')).toHaveAttribute('aria-invalid', 'true')
  })

  it('ignores a returnTo that points to another site', async () => {
    server.use(
      signedOut(),
      http.post('*/api/auth/login', () => HttpResponse.json(member)),
    )
    const { router } = renderRoute('/login?returnTo=%2F%2Fevil.example')

    await fillAndSubmit(member.email, 'correct horse battery')

    await waitFor(() => {
      expect(router.state.location.pathname).toBe('/')
    })
  })
})
