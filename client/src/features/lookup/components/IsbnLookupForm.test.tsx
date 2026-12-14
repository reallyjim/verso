import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { IsbnLookupForm } from '@/features/lookup/components/IsbnLookupForm'

describe('IsbnLookupForm on a phone', () => {
  it('uses a keyboard that has an X, because an ISBN-10 can end in one', async () => {
    const onLookup = vi.fn()
    render(<IsbnLookupForm initialIsbn="" isLooking={false} onLookup={onLookup} />)
    const user = userEvent.setup()

    const input = screen.getByLabelText('Look up by ISBN')
    // "numeric" would show a number pad with no X; phone keyboards read these two attributes.
    expect(input).not.toHaveAttribute('inputmode', 'numeric')
    expect(input).toHaveAttribute('autocapitalize', 'characters')

    await user.type(input, '054792822x')
    await user.click(screen.getByRole('button', { name: 'Look up' }))

    expect(onLookup).toHaveBeenCalledWith('9780547928227')
  })
})
