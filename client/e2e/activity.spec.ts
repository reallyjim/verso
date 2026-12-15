import { expect, test } from '@playwright/test'
import { adminEmail, hasThrowawayStack, signIn } from './helpers.ts'

/**
 * The activity log (docs/SPEC.md 12.9), end to end: an admin changes a book and then finds who did it, and
 * opens that book's history from its detail page. Changes data, so throwaway stacks only.
 */
test.skip(!hasThrowawayStack, 'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run against a throwaway stack.')

test('an admin sees their own change in the log, and a book’s History link filters to it', async ({
  page,
}) => {
  const title = `Activity ${String(Date.now())}${String(Math.floor(Math.random() * 1000))}`
  await signIn(page)
  await page.goto('/books/new')
  await page.getByLabel('Title', { exact: true }).fill(title)
  await page.getByLabel('Contributor 1', { exact: true }).fill('Ursula K. Le Guin')
  await page.getByRole('button', { name: 'Add book' }).click()
  await expect(page.getByRole('heading', { name: title, level: 1 })).toBeVisible()

  await page.getByRole('link', { name: 'History' }).click()

  await expect(page.getByText('Showing the history of one book.')).toBeVisible()
  const row = page.getByRole('row', { name: new RegExp(`Added copy '${title}'`) })
  await expect(row).toContainText(adminEmail)
  await expect(row.getByRole('link', { name: 'View book' })).toBeVisible()

  // The whole log: the first-admin setup is recorded as System.
  await page.getByRole('button', { name: 'Clear filters' }).click()
  await page.getByLabel('User').selectOption('system')
  await expect(page.getByRole('row', { name: /Created the first admin/ })).toContainText('System')
  await expect(page).toHaveURL(/user=system/)
})
