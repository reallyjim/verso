import { describe, expect, it } from 'vitest'
import { authorLink, eraLabel, eraLink, formatLink, percent, signedLink } from '@/features/summary/links'

describe('Summary links', () => {
  it('open the library with the matching filter', () => {
    expect(authorLink('Ursula K. Le Guin')).toBe('/?author=Ursula+K.+Le+Guin')
    expect(formatLink('MassMarketPaperback')).toBe('/?format=MassMarketPaperback')
    expect(signedLink()).toBe('/?signed=true')
  })

  it('give a decade its ten years and "before 1900" everything up to 1899', () => {
    expect(eraLink({ decadeStart: 1960, isBefore1900: false })).toBe('/?yearFrom=1960&yearTo=1969')
    expect(eraLink({ decadeStart: 1800, isBefore1900: true })).toBe('/?yearTo=1899')
    expect(eraLabel({ decadeStart: 1960, isBefore1900: false })).toBe('1960s')
    expect(eraLabel({ decadeStart: 1800, isBefore1900: true })).toBe('Before 1900')
  })

  it('round a share to a whole percent, and never divide by zero', () => {
    expect(percent(1, 3)).toBe(33)
    expect(percent(0, 0)).toBe(0)
  })
})
