import { render } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { CoverPlaceholder } from '@/components/shared/CoverPlaceholder'
import { hashText } from '@/components/shared/hash-text'

describe('CoverPlaceholder', () => {
  it('draws the title and author, hidden from screen readers', () => {
    const { container } = render(<CoverPlaceholder title="Dune" author="Frank Herbert" />)

    expect(container.firstElementChild).toHaveAttribute('aria-hidden', 'true')
    expect(container).toHaveTextContent('Dune')
    expect(container).toHaveTextContent('Frank Herbert')
  })

  it('leaves the author out when there is none', () => {
    const { container } = render(<CoverPlaceholder title="Beowulf" />)

    expect(container).toHaveTextContent('Beowulf')
    expect(container.querySelectorAll('span')).toHaveLength(1)
  })

  it('always gives the same title the same theme color, and uses theme variables only', () => {
    const first = render(<CoverPlaceholder title="The Hobbit" />).container.firstElementChild
    const second = render(<CoverPlaceholder title="The Hobbit" />).container.firstElementChild

    expect(first?.getAttribute('data-tone')).toBe(second?.getAttribute('data-tone'))
    expect(first?.getAttribute('style')).toMatch(/var\(--chart-[1-5]\)/)
    expect(first?.getAttribute('style')).not.toMatch(/#[0-9a-f]{3,6}|rgb/i)
  })

  it('spreads different titles over the available tones', () => {
    const tones = new Set(
      ['Dune', 'Beowulf', 'Emma', 'Ulysses', 'The Hobbit', 'Neuromancer', 'Kindred', 'Solaris'].map(
        (title) => hashText(title) % 5,
      ),
    )

    expect(tones.size).toBeGreaterThan(2)
  })
})
