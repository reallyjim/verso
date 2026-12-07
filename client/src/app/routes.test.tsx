import { screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { renderRoute } from '@/test/render'

describe('routes', () => {
  it('shows the library at the root URL', async () => {
    renderRoute('/')

    expect(await screen.findByRole('heading', { name: 'Library' })).toBeInTheDocument()
    expect(screen.getByText('Verso')).toBeInTheDocument()
  })

  it('shows a not-found page with a way back for unknown paths', async () => {
    renderRoute('/no/such/page')

    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back to the library' })).toHaveAttribute('href', '/')
  })
})
