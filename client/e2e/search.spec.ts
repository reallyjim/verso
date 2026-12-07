import { expect, test, type Page } from '@playwright/test'
import { hasThrowawayStack, signIn } from './helpers.ts'

/**
 * Search and filter end to end (docs/SPEC.md 9 and 17, acceptance criterion 8): a typo still finds the books,
 * filters and sort combine with the search, and the view lives in the URL, so reload and back reproduce it.
 *
 * It adds books, so it runs only against a throwaway stack (see e2e/helpers.ts). The books carry a word made
 * up for this run, so books from earlier runs never match.
 */
test.skip(!hasThrowawayStack, 'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run against a throwaway stack.')

async function addBook(page: Page, title: string, year: string, format: string) {
  await page.goto('/books/new')
  await page.getByLabel('Title', { exact: true }).fill(title)
  await page.getByLabel('Contributor 1', { exact: true }).fill('Mirela Vantongeren')
  await page.getByLabel('Year published', { exact: true }).fill(year)
  await page.getByLabel('Format', { exact: true }).selectOption(format)
  await page.getByRole('button', { name: 'Add book' }).click()
  await expect(page.getByRole('heading', { name: title, level: 1 })).toBeVisible()
}

async function deleteBook(page: Page, title: string) {
  await page.getByRole('link', { name: title }).click()
  await page.getByRole('button', { name: 'Delete' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Delete' }).click()
  await expect(page.getByText('Book deleted', { exact: true })).toBeVisible()
}

test('search with a typo, filter, sort and switch views, with the view kept in the URL', async ({ page }) => {
  const run = String(Date.now())
  const harbour = `Quillon Harbour ${run}`
  const lantern = `Quillon Lantern ${run}`
  await signIn(page)
  await addBook(page, harbour, '1950', 'Hardcover')
  await addBook(page, lantern, '1990', 'Paperback')
  await page.getByRole('link', { name: 'Library' }).first().click()
  const books = page.getByRole('list', { name: 'Books' })

  // Search, with "quilon" misspelt
  await page.getByRole('searchbox', { name: 'Search books' }).fill(`quilon ${run}`)
  await expect(page.getByText('2 matches')).toBeVisible()
  await expect(books.getByRole('link', { name: harbour })).toBeVisible()
  await expect(books.getByRole('link', { name: lantern })).toBeVisible()
  await expect(page).toHaveURL(new RegExp(`\\?q=quilon\\+${run}$`))

  // Filter: hardcovers only
  await page.getByRole('button', { name: 'Filters' }).click()
  await page.getByRole('dialog').getByLabel('Format').selectOption('Hardcover')
  await page.getByRole('dialog').getByRole('button', { name: 'Show results' }).click()
  await expect(page.getByText('1 match')).toBeVisible()
  await expect(books.getByRole('link', { name: lantern })).toHaveCount(0)

  // Reload: the same view
  await page.reload()
  await expect(page.getByRole('searchbox', { name: 'Search books' })).toHaveValue(`quilon ${run}`)
  await expect(page.getByRole('button', { name: 'Remove filter: Hardcover' })).toBeVisible()
  await expect(books.getByRole('link', { name: harbour })).toBeVisible()
  await expect(page.getByText('1 match')).toBeVisible()

  // Drop the filter and sort by title, Z to A
  await page.getByRole('button', { name: 'Remove filter: Hardcover' }).click()
  await page.getByRole('combobox', { name: 'Sort by' }).selectOption({ label: 'Title (Z to A)' })
  await expect(books.getByRole('link')).toHaveText([lantern, harbour])

  // Back steps through the earlier views, forward returns
  await page.goBack()
  await expect(page.getByRole('combobox', { name: 'Sort by' })).toHaveValue('Relevance:Desc')
  await expect(page.getByText('2 matches')).toBeVisible()
  await page.goBack()
  await expect(page.getByText('1 match')).toBeVisible()
  await page.goForward()
  await page.goForward()
  await expect(books.getByRole('link')).toHaveText([lantern, harbour])

  // The list view shows the same books as table rows
  await page.getByRole('button', { name: 'List' }).click()
  const table = page.getByRole('table', { name: 'Books' })
  await expect(table.getByRole('row', { name: new RegExp(lantern) })).toContainText('1990')
  await expect(page).toHaveURL(/view=list/)

  // Tidy up
  await deleteBook(page, lantern)
  await page.goto(`/?q=${run}`)
  await deleteBook(page, harbour)
})
