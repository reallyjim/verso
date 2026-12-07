/**
 * The one place the client parses an ISBN (CLAUDE.md rule 16): what a handheld scanner sends, what a user
 * types, and what is pasted all go through here, so they behave the same. Pure (no React, no I/O), so it is
 * easy to unit test. The server checks again with its own Isbn type; this is for instant feedback.
 *
 * Accepts:
 * - ISBN-13 (978/979 prefix), with or without hyphens and spaces;
 * - ISBN-10 (last character may be X), converted to ISBN-13;
 * - a scanned EAN-13 with a 2- or 5-digit price add-on (15 or 18 digits): the add-on is dropped.
 * Rejects other barcodes (e.g. a grocery EAN-13) and wrong check digits, with a message for the user.
 */
export type ScanResult =
  | { ok: true; isbn13: string }
  | { ok: false; reason: 'empty' | 'not-an-isbn' | 'not-a-book' | 'bad-check-digit'; message: string }

export function normalizeScan(raw: string): ScanResult {
  const input = raw.replace(/[\s-]/g, '').toUpperCase()

  if (input === '') return fail('empty', 'Enter an ISBN.')

  // EAN-13 plus a price add-on, as some scanners send it: keep the first 13 digits.
  const code = /^\d{15}$|^\d{18}$/.test(input) ? input.slice(0, 13) : input

  if (/^\d{13}$/.test(code)) {
    if (!code.startsWith('978') && !code.startsWith('979')) {
      return fail('not-a-book', 'This barcode is not a book ISBN (an ISBN-13 starts with 978 or 979).')
    }
    if (isbn13CheckDigit(code) !== code[12]) return badCheckDigit()
    return { ok: true, isbn13: code }
  }

  if (/^\d{9}[\dX]$/.test(code)) {
    if (isbn10CheckDigit(code) !== code[9]) return badCheckDigit()
    const body = `978${code.slice(0, 9)}`
    return { ok: true, isbn13: body + isbn13CheckDigit(body) }
  }

  return fail(
    'not-an-isbn',
    'This is not an ISBN. An ISBN has 10 or 13 digits (the last of an ISBN-10 may be X).',
  )
}

function fail(reason: Exclude<ScanResult, { ok: true }>['reason'], message: string): ScanResult {
  return { ok: false, reason, message }
}

function badCheckDigit(): ScanResult {
  return fail('bad-check-digit', 'This ISBN’s check digit is wrong. Check it for a typo.')
}

/** ISBN-13: weights alternate 1 and 3 over the first 12 digits. */
function isbn13CheckDigit(digits: string): string {
  let sum = 0
  for (let i = 0; i < 12; i++) sum += Number(digits[i]) * (i % 2 === 0 ? 1 : 3)
  return String((10 - (sum % 10)) % 10)
}

/** ISBN-10: weights 10 down to 2 over the first 9 digits; a check value of 10 is written X. */
function isbn10CheckDigit(digits: string): string {
  let sum = 0
  for (let i = 0; i < 9; i++) sum += Number(digits[i]) * (10 - i)
  const check = (11 - (sum % 11)) % 11
  return check === 10 ? 'X' : String(check)
}
