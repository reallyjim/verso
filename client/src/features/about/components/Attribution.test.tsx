import { screen } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { member, signedInAs } from '@/test/auth-handlers'
import { server } from '@/test/msw-server'
import { renderRoute } from '@/test/render'

describe('Attribution in the footer (docs/SPEC.md 10.5)', () => {
  it('credits Open Library with a link', async () => {
    server.use(signedInAs(member))
    renderRoute('/')

    const footer = await screen.findByRole('contentinfo')
    expect(footer).toHaveTextContent('Book data and covers from Open Library.')
    expect(screen.getByRole('link', { name: 'Open Library' })).toHaveAttribute(
      'href',
      'https://openlibrary.org',
    )
    expect(screen.queryByRole('link', { name: 'Google Books' })).not.toBeInTheDocument()
  })

  it('adds Google Books when that provider is configured', async () => {
    server.use(
      signedInAs(member),
      http.get('*/api/about', () => HttpResponse.json({ googleBooksEnabled: true })),
    )
    renderRoute('/')

    expect(await screen.findByRole('link', { name: 'Google Books' })).toHaveAttribute(
      'href',
      'https://books.google.com',
    )
    expect(screen.getByRole('contentinfo')).toHaveTextContent(
      'Book data and covers from Open Library and Google Books.',
    )
  })
})
