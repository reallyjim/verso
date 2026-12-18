import { expect, test } from '@playwright/test'
import { hasThrowawayStack, signIn } from './helpers.ts'

/**
 * An admin tidies a tag on the Tags page (docs/SPEC.md 12.10): rename, then delete. Changes data, so
 * throwaway stacks only.
 */
test.skip(!hasThrowawayStack, 'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run against a throwaway stack.')

test('an admin renames a tag and deletes it', async ({ page }) => {
  const stamp = String(Date.now())
  const title = `Tag Book ${stamp}`
  const tag = `scifi-${stamp}`
  const renamed = `Sci-Fi ${stamp}`
  await signIn(page)

  // A book with a new tag
  await page.getByRole('link', { name: 'Add book' }).first().click()
  await page.getByLabel('Title', { exact: true }).fill(title)
  await page.getByLabel('Contributor 1', { exact: true }).fill('Ursula K. Le Guin')
  await page.getByLabel('Year published', { exact: true }).fill('1968')
  await page.getByLabel('Format', { exact: true }).selectOption('Paperback')
  await page.getByLabel('Tags', { exact: true }).fill(tag)
  await page.getByLabel('Tags', { exact: true }).press('Enter')
  await page.getByRole('button', { name: 'Add book' }).click()
  await expect(page.getByRole('heading', { name: title, level: 1 })).toBeVisible()

  // Rename it on the Tags page; the book shows the new name
  await page.getByRole('link', { name: 'Tags' }).click()
  await page.getByLabel('Search tags').fill(stamp)
  await page.getByRole('button', { name: `Rename ${tag}` }).click()
  await page.getByLabel('New name').fill(renamed)
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByText('Tag renamed', { exact: true })).toBeVisible()
  await page.getByRole('link', { name: renamed }).click()
  await expect(page.getByRole('link', { name: title })).toBeVisible()

  // Delete it; the book stays, without the tag
  await page.getByRole('link', { name: 'Tags' }).click()
  await page.getByLabel('Search tags').fill(stamp)
  await page.getByRole('button', { name: `Delete ${renamed}` }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Delete tag' }).click()
  await expect(page.getByText('Tag deleted', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: `Rename ${renamed}` })).toHaveCount(0)
})
