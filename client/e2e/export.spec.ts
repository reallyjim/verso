import { readFile } from 'node:fs/promises'
import { expect, test, type Locator, type Page } from '@playwright/test'
import { hasThrowawayStack, signIn } from './helpers.ts'

/**
 * Export end to end (docs/SPEC.md 13 and 17, acceptance criterion 11): from a filtered library page, the
 * export page offers just those books, and the browser downloads them as JSON and as CSV.
 *
 * It adds books, so it runs only against a throwaway stack (see e2e/helpers.ts). The books carry a number
 * made up for this run, and the export keeps the search for it, so books from other runs are left out.
 */
test.skip(!hasThrowawayStack, 'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run against a throwaway stack.')

async function addBook(page: Page, title: string, notes: string) {
  await page.goto('/books/new')
  await page.getByLabel('Title', { exact: true }).fill(title)
  await page.getByLabel('Contributor 1', { exact: true }).fill('Odile Marchetti')
  await page.getByLabel('Notes', { exact: true }).fill(notes)
  await page.getByRole('button', { name: 'Add book' }).click()
  await expect(page.getByRole('heading', { name: title, level: 1 })).toBeVisible()
}

/** Clicks a download link and returns the saved file's name and bytes. */
async function download(page: Page, link: Locator) {
  const [file] = await Promise.all([page.waitForEvent('download'), link.click()])
  return { name: file.suggestedFilename(), bytes: await readFile(await file.path()) }
}

interface ExportedCopy {
  personalNotes: string | null
  edition: { title: string; authors: { name: string; role: string }[] }
}

test('export the current search results as JSON and CSV', async ({ page }) => {
  // Random digits too: parallel workers can start in the same millisecond.
  const run = `${String(Date.now())}${String(Math.floor(Math.random() * 1000)).padStart(3, '0')}`
  const first = `Ostrander Atlas ${run}`
  const second = `Ostrander Ledger ${run}`
  await signIn(page)
  await addBook(page, first, 'Map pages, foxed')
  await addBook(page, second, 'Bought "as is"')

  // Search the library, then follow its Export link
  await page.goto(`/?q=${run}`)
  await expect(page.getByText('2 matches')).toBeVisible()
  await page.getByRole('region', { name: 'Library' }).getByRole('link', { name: 'Export' }).click()
  await expect(page.getByRole('heading', { name: 'Export', level: 1 })).toBeVisible()
  await expect(page.getByRole('radio', { name: 'Only the current results (2 books)' })).toBeChecked()

  // JSON: one document holding just these books, with their details
  const json = await download(page, page.getByRole('link', { name: 'Download 2 books' }))
  expect(json.name).toMatch(/^verso-export-\d{4}-\d{2}-\d{2}\.json$/)
  const document = JSON.parse(json.bytes.toString('utf8')) as {
    schemaVersion: number
    copies: ExportedCopy[]
  }
  expect(document.schemaVersion).toBe(1)
  expect(document.copies.map((c) => c.edition.title).sort()).toEqual([first, second])
  const ledger = document.copies.find((c) => c.edition.title === second)
  expect(ledger?.personalNotes).toBe('Bought "as is"')
  expect(ledger?.edition.authors).toEqual([{ name: 'Odile Marchetti', role: 'Author' }])

  // CSV: UTF-8 with a byte order mark, a header row, one escaped row per book
  await page.getByRole('radio', { name: 'CSV' }).click()
  const csv = await download(page, page.getByRole('link', { name: 'Download 2 books' }))
  expect(csv.name).toMatch(/^verso-export-\d{4}-\d{2}-\d{2}\.csv$/)
  expect([...csv.bytes.subarray(0, 3)]).toEqual([0xef, 0xbb, 0xbf])
  const lines = csv.bytes.subarray(3).toString('utf8').trimEnd().split('\r\n')
  expect(lines[0]).toMatch(/^Title,Subtitle,Authors,/)
  expect(lines).toHaveLength(3)
  expect(lines.join('\n')).toContain('"Map pages, foxed"')
  expect(lines.join('\n')).toContain('"Bought ""as is"""')

  // Tidy up
  for (const title of [first, second]) {
    await page.goto(`/?q=${run}`)
    await page.getByRole('link', { name: title }).click()
    await page.getByRole('button', { name: 'Delete' }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Delete' }).click()
    await expect(page.getByText('Book deleted', { exact: true })).toBeVisible()
  }
})
