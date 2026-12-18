import { expect, test } from '@playwright/test'
import { hasThrowawayStack, signIn } from './helpers.ts'

/**
 * Needs attention (docs/SPEC.md 12.7), end to end: a book with no year appears under "No publication year",
 * and filling the year in removes it. Changes data, so it runs only against a throwaway stack.
 */
test.skip(!hasThrowawayStack, 'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run against a throwaway stack.')

test('fix a book from Needs attention', async ({ page }) => {
  const title = `Attention ${String(Date.now())}${String(Math.floor(Math.random() * 1000))}`
  await signIn(page)
  await page.goto('/books/new')
  await page.getByLabel('Title', { exact: true }).fill(title)
  await page.getByLabel('Contributor 1', { exact: true }).fill('Ursula K. Le Guin')
  await page.getByRole('button', { name: 'Add book' }).click()
  await expect(page.getByRole('heading', { name: title, level: 1 })).toBeVisible()

  await page.getByRole('link', { name: 'Needs attention' }).click()
  // Search for just this book, so other specs' data does not matter.
  await page.getByRole('searchbox', { name: 'Search books' }).fill(title)
  await page.keyboard.press('Enter')
  const card = page.getByRole('region', { name: /No publication year/ })
  await card.getByRole('button').click()
  await card.getByRole('link', { name: `Edit ${title}` }).click()
  await page.getByLabel('Year published', { exact: true }).fill('1999')
  await page.getByRole('button', { name: 'Save changes' }).click()
  await expect(page.getByText('Changes saved', { exact: true })).toBeVisible()

  await page.getByRole('link', { name: 'Needs attention' }).click()
  await page.getByRole('searchbox', { name: 'Search books' }).fill(title)
  await page.keyboard.press('Enter')
  await expect(page.getByRole('region', { name: /No publication year/ })).toContainText('No matches')
})

test('resolve a possible-duplicate group: both are real, then delete one', async ({ page }) => {
  const title = `Twin ${String(Date.now())}${String(Math.floor(Math.random() * 1000))}`
  await signIn(page)
  // Two books by hand with no ISBN, same title, author and format: a possible duplicate.
  for (let i = 0; i < 2; i++) {
    await page.goto('/books/new')
    await page.getByLabel('Title', { exact: true }).fill(title)
    await page.getByLabel('Contributor 1', { exact: true }).fill('Ursula K. Le Guin')
    await page.getByRole('button', { name: 'Add book' }).click()
    await expect(page.getByRole('heading', { name: title, level: 1 })).toBeVisible()
  }

  const open = async () => {
    await page.getByRole('link', { name: 'Needs attention' }).click()
    await page.getByRole('searchbox', { name: 'Search books' }).fill(title)
    await page.keyboard.press('Enter')
    return page.getByRole('region', { name: /Possible duplicates/ })
  }

  const card = await open()
  await card.getByRole('button', { name: /Possible duplicates/ }).click()
  await card.getByRole('button', { name: /Both are real/ }).click()
  await expect(page.getByText('Marked as not duplicates')).toBeVisible()
  await expect(card).toContainText('No matches')

  // Undo brings the group back; deleting one copy then ends it (one copy is left).
  await page.getByRole('button', { name: 'Undo' }).click()
  await expect(card.getByRole('button', { name: /Both are real/ })).toBeVisible()
  await card
    .getByRole('button', { name: new RegExp(`^Delete ${title}`) })
    .first()
    .click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Delete' }).click()
  await expect(page.getByText('Book deleted', { exact: true })).toBeVisible()
  await expect(card).toContainText('No matches')
})
