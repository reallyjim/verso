import { expect, test, type Page } from '@playwright/test'
import { hasThrowawayStack, signIn } from './helpers.ts'

/**
 * Delete, Undo, and the Trash page (docs/SPEC.md 12.8), end to end. Changes data, so it runs only against a
 * throwaway stack (see e2e/helpers.ts). It never empties the whole Trash: other specs run in parallel.
 */
test.skip(!hasThrowawayStack, 'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run against a throwaway stack.')

const uniqueTitle = (label: string) =>
  `Trash ${label} ${String(Date.now())}${String(Math.floor(Math.random() * 1000))}`

async function addBook(page: Page, title: string) {
  await page.goto('/books/new')
  await page.getByLabel('Title', { exact: true }).fill(title)
  await page.getByLabel('Contributor 1', { exact: true }).fill('Ursula K. Le Guin')
  await page.getByRole('button', { name: 'Add book' }).click()
  await expect(page.getByRole('heading', { name: title, level: 1 })).toBeVisible()
}

async function deleteOpenBook(page: Page) {
  await page.getByRole('button', { name: 'Delete' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Delete' }).click()
  await expect(page.getByText('Book deleted', { exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Library' })).toBeVisible()
}

test('delete a book, then bring it back with Undo', async ({ page }) => {
  const title = uniqueTitle('undo')
  await signIn(page)
  await addBook(page, title)

  await deleteOpenBook(page)
  await expect(page.getByRole('link', { name: title })).toHaveCount(0)
  await page.getByRole('button', { name: 'Undo' }).click()

  await expect(page.getByText('Book restored', { exact: true })).toBeVisible()
  await expect(page.getByRole('link', { name: title })).toBeVisible()
})

test('restore a deleted book from the Trash', async ({ page }) => {
  const title = uniqueTitle('restore')
  await signIn(page)
  await addBook(page, title)
  await deleteOpenBook(page)

  await page.getByRole('link', { name: 'Trash', exact: true }).click()
  const row = page.getByRole('row', { name: new RegExp(title) })
  await expect(row).toContainText('days left')
  await row.getByRole('button', { name: `Restore ${title}` }).click()
  await expect(row).toHaveCount(0)

  await page.getByRole('link', { name: 'Library' }).first().click()
  await expect(page.getByRole('link', { name: title })).toBeVisible()
})

test('delete a book forever from the Trash, after confirming', async ({ page }) => {
  const title = uniqueTitle('forever')
  await signIn(page)
  await addBook(page, title)
  await deleteOpenBook(page)

  await page.getByRole('link', { name: 'Trash', exact: true }).click()
  const row = page.getByRole('row', { name: new RegExp(title) })
  await row.getByRole('button', { name: `Delete ${title} forever` }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Delete forever' }).click()
  await expect(row).toHaveCount(0)

  await page.getByRole('link', { name: 'Library' }).first().click()
  await expect(page.getByRole('link', { name: title })).toHaveCount(0)
})
