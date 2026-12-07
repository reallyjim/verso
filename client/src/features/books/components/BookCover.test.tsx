import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { BookCover } from '@/features/books/components/BookCover'

describe('BookCover', () => {
  it('shows the cover from the API, described for screen readers', () => {
    render(<BookCover coverId="abc" title="Dune" />)

    expect(screen.getByRole('img', { name: 'Cover of Dune' })).toHaveAttribute('src', '/api/covers/abc')
  })

  it('shows the placeholder when there is no cover', () => {
    const { container } = render(<BookCover coverId={null} title="Dune" />)

    expect(screen.queryByRole('img')).not.toBeInTheDocument()
    expect(container.querySelector('[aria-hidden="true"]')).toBeInTheDocument()
  })

  it('falls back to the placeholder when the cover fails to load, and tries a new cover again', () => {
    const { rerender } = render(<BookCover coverId="broken" title="Dune" />)

    fireEvent.error(screen.getByRole('img'))
    expect(screen.queryByRole('img')).not.toBeInTheDocument()

    rerender(<BookCover coverId="new" title="Dune" />)
    expect(screen.getByRole('img', { name: 'Cover of Dune' })).toHaveAttribute('src', '/api/covers/new')
  })
})
