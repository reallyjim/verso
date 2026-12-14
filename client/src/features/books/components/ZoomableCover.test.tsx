import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { ZoomableCover } from '@/features/books/components/ZoomableCover'

describe('ZoomableCover', () => {
  it('opens the cover in a large popup, and closes it when the large cover is clicked', async () => {
    const user = userEvent.setup()
    render(<ZoomableCover coverId="abc" title="Dune" />)

    await user.click(screen.getByRole('button', { name: 'View larger cover of Dune' }))
    const dialog = await screen.findByRole('dialog', { name: 'Cover of Dune' })
    expect(dialog.querySelector('img')).toHaveAttribute('src', '/api/covers/abc')

    await user.click(screen.getByRole('button', { name: 'Close cover' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('does not offer a popup for the generated placeholder', () => {
    render(<ZoomableCover coverId={null} title="Dune" />)

    expect(screen.queryByRole('button')).not.toBeInTheDocument()
  })
})
