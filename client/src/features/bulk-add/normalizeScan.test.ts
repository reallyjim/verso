import { describe, expect, it } from 'vitest'
import { normalizeScan } from '@/features/bulk-add/normalizeScan'

const hobbit = '9780547928227'

describe('normalizeScan', () => {
  it.each([
    ['an ISBN-13', '9780547928227'],
    ['an ISBN-13 with hyphens and spaces', ' 978-0-547-92822-7 '],
    ['an ISBN-10 with an X check digit', '054792822X'],
    ['an ISBN-10 with a lower-case x', '0-547-92822-x'],
    ['a scan with a 5-digit price add-on (18 digits)', '978054792822751299'],
    ['a scan with a 2-digit add-on (15 digits)', '978054792822712'],
  ])('accepts %s', (_, input) => {
    expect(normalizeScan(input)).toEqual({ ok: true, isbn13: hobbit })
  })

  it('accepts a 979 ISBN-13', () => {
    expect(normalizeScan('979 8999999993')).toEqual({
      ok: true,
      isbn13: '9798999999993',
    })
  })

  it.each([
    ['empty input', '  ', 'empty'],
    ['a wrong ISBN-13 check digit', '9780547928228', 'bad-check-digit'],
    ['a wrong ISBN-10 check digit', '0547928221', 'bad-check-digit'],
    ['a grocery barcode', '4006381333931', 'not-a-book'],
    ['too few digits', '12345', 'not-an-isbn'],
    ['letters', 'hobbit', 'not-an-isbn'],
    ['an X inside an ISBN-13', '978054792822X', 'not-an-isbn'],
  ])('rejects %s', (_, input, reason) => {
    const result = normalizeScan(input)
    expect(result.ok).toBe(false)
    expect(result).toMatchObject({ reason, message: expect.any(String) as string })
  })
})
