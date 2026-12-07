import { expect, test, type Page } from '@playwright/test'
import { hasThrowawayStack, signIn } from './helpers.ts'

/**
 * A bulk-add scanning session end to end (docs/SPEC.md 8.5 and 17; acceptance criteria 18 to 21), driven by
 * simulated scanner keystrokes: digits typed in quick succession, then Enter, into whatever has focus, as a
 * HID scanner does. Lookups go to the stub book server, so it needs E2E_STUBBED_LOOKUP=1 like lookup.spec.ts.
 */
test.skip(
  !hasThrowawayStack || process.env.E2E_STUBBED_LOOKUP !== '1',
  'Set E2E_STUBBED_LOOKUP=1 and run against a throwaway stack with the stub book server.',
)

/** A valid ISBN-13 no book database knows, different on every run. */
function unknownIsbn(): string {
  const random = String(Math.floor(Math.random() * 1000)).padStart(3, '0')
  const body = `979${String(Date.now()).slice(-6)}${random}`
  let sum = 0
  for (let i = 0; i < 12; i++) sum += Number(body[i]) * (i % 2 === 0 ? 1 : 3)
  return body + String((10 - (sum % 10)) % 10)
}

/** What a HID scanner does: type the code fast into the focused element, then press Enter. */
async function scanWithScanner(page: Page, code: string) {
  await page.keyboard.type(code, { delay: 5 })
  await page.keyboard.press('Enter')
}

test('scan books into a session, fix an unknown one, and save them with the session defaults', async ({
  page,
}) => {
  const isbn = unknownIsbn()
  const title = `Scanned Book ${isbn}`
  const location = `Box ${isbn.slice(-6)}`
  await signIn(page)
  await page.getByRole('link', { name: 'Bulk add' }).click()
  const scanInput = page.getByLabel('Scan or type an ISBN')
  await expect(scanInput).toBeFocused()
  const queue = page.getByRole('list', { name: 'Queue' })
  const lastScan = page.getByRole('region', { name: 'Last scan' })

  // Session defaults
  await page.getByText('Session defaults').click()
  await page.getByLabel('Location', { exact: true }).fill(location)

  // An unknown book: scanned, not found
  await scanInput.focus()
  await scanWithScanner(page, isbn)
  await expect(lastScan.getByText('Not found')).toBeVisible()

  // A grocery barcode is rejected on the spot
  await scanWithScanner(page, '4006381333931')
  await expect(lastScan.getByText(/not a book ISBN/)).toBeVisible()

  // A reload keeps the queue (but not the rejected code) and the defaults
  await page.reload()
  await expect(queue.getByRole('article', { name: isbn })).toContainText('Not found')
  await expect(queue.getByRole('article')).toHaveCount(1)
  await page.getByText('Session defaults').click()
  await expect(page.getByLabel('Location', { exact: true })).toHaveValue(location)

  // Enter it by hand; it comes back to the queue as found
  await queue.getByRole('article', { name: isbn }).getByRole('button', { name: 'Enter manually' }).click()
  const dialog = page.getByRole('dialog', { name: 'Enter the book' })
  await dialog.getByLabel('Title', { exact: true }).fill(title)
  await dialog.getByLabel('Contributor 1', { exact: true }).fill('Ada Baker')
  await dialog.getByRole('button', { name: 'Add to queue' }).click()
  await expect(queue.getByRole('article', { name: title })).toContainText('Found')
  await expect(scanInput).toBeFocused()

  // Scanning it again a moment later is a second copy; the same scan twice within a second is not
  await page.waitForTimeout(1100)
  await scanWithScanner(page, isbn)
  await scanWithScanner(page, isbn)
  await expect(queue.getByRole('article', { name: title })).toContainText('2 copies')

  // Save: two copies, both with the session's location
  await page.getByRole('button', { name: 'Save 2 books' }).click()
  await expect(page.getByText('Added 2 books', { exact: true })).toBeVisible()
  await expect(page.getByText(/Scanned books appear here/)).toBeVisible()

  await page.goto(`/?q=${isbn}&view=list`)
  const table = page.getByRole('table', { name: 'Books' })
  await expect(table.getByRole('link', { name: title })).toHaveCount(2)
  await table.getByRole('link', { name: title }).first().click()
  await expect(page.getByText(location)).toBeVisible()

  // Tidy up
  for (let i = 0; i < 2; i++) {
    await page.goto(`/?q=${isbn}`)
    await page.getByRole('link', { name: title }).first().click()
    await page.getByRole('button', { name: 'Delete' }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Delete' }).click()
    await expect(page.getByText('Book deleted', { exact: true })).toBeVisible()
  }
})
