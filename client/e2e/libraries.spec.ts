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
