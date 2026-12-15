import { expect, test } from '@playwright/test'
import { hasThrowawayStack, signIn } from './helpers.ts'

/** An admin adds a library on the Users page (docs/SPEC.md 5.1). Changes data, so throwaway stacks only. */
test.skip(!hasThrowawayStack, 'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run against a throwaway stack.')

test('an admin adds a library and sees it listed', async ({ page }) => {
  const name = `Cabin ${String(Date.now())}`
  await signIn(page)
  await page.goto('/admin/users')

  const form = page.getByRole('form', { name: 'New library' })
  await form.getByLabel('Library name').fill(name)
  await form.getByRole('button', { name: 'Add library' }).click()

  await expect(page.getByText('Library created', { exact: true })).toBeVisible()
  await expect(page.getByRole('region', { name: 'Libraries' }).getByText(name)).toBeVisible()
})

test('an admin renames a library', async ({ page }) => {
  const name = `Loft ${String(Date.now())}`
  const renamed = `${name} (renamed)`
  await signIn(page)
  await page.goto('/admin/users')
  const form = page.getByRole('form', { name: 'New library' })
  await form.getByLabel('Library name').fill(name)
  await form.getByRole('button', { name: 'Add library' }).click()
  const libraries = page.getByRole('region', { name: 'Libraries' })
  await expect(libraries.getByText(name)).toBeVisible()

  await libraries.getByRole('button', { name: `Rename ${name}` }).click()
  await libraries.getByLabel('New name').fill(renamed)
  await libraries.getByRole('button', { name: 'Save' }).click()

  await expect(page.getByText('Library renamed', { exact: true })).toBeVisible()
  await expect(libraries.getByText(renamed)).toBeVisible()
})

test('an admin deletes an empty library', async ({ page }) => {
  const name = `Shed ${String(Date.now())}`
  await signIn(page)
  await page.goto('/admin/users')
  const form = page.getByRole('form', { name: 'New library' })
  await form.getByLabel('Library name').fill(name)
  await form.getByRole('button', { name: 'Add library' }).click()
  const libraries = page.getByRole('region', { name: 'Libraries' })
  await expect(libraries.getByText(name)).toBeVisible()

  await libraries.getByRole('button', { name: `Delete ${name}` }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Delete library' }).click()

  await expect(page.getByText('Library deleted', { exact: true })).toBeVisible()
  await expect(libraries.getByText(name)).toHaveCount(0)
})
