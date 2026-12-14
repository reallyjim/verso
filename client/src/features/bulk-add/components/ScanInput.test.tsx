import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { ScanInput } from '@/features/bulk-add/components/ScanInput'

describe('ScanInput on a phone', () => {
  it('uses a keyboard that has an X, and passes a typed ISBN-10 ending in x on', async () => {
    const onScan = vi.fn()
    render(<ScanInput inputRef={null} onScan={onScan} />)
    const user = userEvent.setup()

    const input = screen.getByLabelText('Scan or type an ISBN')
    // "numeric" would show a number pad with no X; phone keyboards read these two attributes.
    expect(input).not.toHaveAttribute('inputmode', 'numeric')
    expect(input).toHaveAttribute('autocapitalize', 'characters')

    await user.type(input, '054792822x{Enter}')

    expect(onScan).toHaveBeenCalledWith('054792822x') // normalizeScan upper-cases it
  })
})
