import { expect, test, type Page } from '@playwright/test'

/**
 * Manual add, edit with a signed note, and delete (docs/SPEC.md 17), end to end.
 *
 * Like auth.spec.ts, this changes data, so it runs only against a throwaway stack (E2E_ADMIN_EMAIL and
 * E2E_ADMIN_PASSWORD; see README, "Tests"). playwright.config.ts runs auth.spec.ts first; this signs in
 * with the password it chose, or does the first-run change itself when run on its own (--project chromium).
 */
const adminEmail = process.env.E2E_ADMIN_EMAIL ?? ''
const initialPassword = process.env.E2E_ADMIN_PASSWORD ?? ''
const changedPassword = `${initialPassword}-changed`

test.skip(
  !adminEmail || !initialPassword,
  'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run against a throwaway stack.',
)

async function signIn(page: Page) {
  await page.goto('/login')
  await page.getByLabel('Email').fill(adminEmail)
  await page.getByLabel('Password', { exact: true }).fill(changedPassword)
  await page.getByRole('button', { name: 'Sign in' }).click()
  const changePassword = page.getByRole('heading', { name: 'Choose a new password' })
  const library = page.getByRole('heading', { name: 'Library' })
  const wrongPassword = page.getByText('Invalid email or password.')
  await expect(library.or(changePassword).or(wrongPassword)).toBeVisible()

  if (await wrongPassword.isVisible()) {
    // auth.spec.ts has not run on this stack yet: sign in with the initial password and change it.
    await page.getByLabel('Password', { exact: true }).fill(initialPassword)
    await page.getByRole('button', { name: 'Sign in' }).click()
    await page.getByLabel('Current password').fill(initialPassword)
    await page.getByLabel('New password', { exact: true }).fill(changedPassword)
    await page.getByLabel('Confirm new password').fill(changedPassword)
    await page.getByRole('button', { name: 'Change password' }).click()
  }
  await expect(library).toBeVisible()
}

test('add a book by hand, edit it with a signed note, and delete it', async ({ page }) => {
  const title = `E2E Book ${String(Date.now())}`
  await signIn(page)

  // Add
  await page.getByRole('link', { name: 'Add book' }).first().click()
  await page.getByLabel('Title', { exact: true }).fill(title)
  await page.getByLabel('Contributor 1', { exact: true }).fill('Ursula K. Le Guin')
  await page.getByLabel('Year published', { exact: true }).fill('1968')
  await page.getByLabel('Format', { exact: true }).selectOption('Paperback')
  await page.getByLabel('Tags', { exact: true }).fill('Fantasy')
  await page.getByLabel('Tags', { exact: true }).press('Enter')
  await page.getByRole('button', { name: 'Add book' }).click()

  await expect(page.getByRole('heading', { name: title, level: 1 })).toBeVisible()
  await expect(page.getByText('Book added', { exact: true })).toBeVisible()

  // Edit: mark it signed with a note
  await page.getByRole('link', { name: 'Edit' }).click()
  await page.getByRole('checkbox', { name: 'Signed' }).click()
  await page.getByLabel('Signature notes', { exact: true }).fill('Signed at the 2019 Decatur Book Festival')
  await page.getByLabel('Location', { exact: true }).fill('Study, shelf 3')
  await page.getByRole('button', { name: 'Save changes' }).click()

  await expect(page.getByText('Signed at the 2019 Decatur Book Festival')).toBeVisible()
  await expect(page.getByRole('list', { name: 'Flags' }).getByText('Signed')).toBeVisible()
  await expect(page.getByText('Study, shelf 3')).toBeVisible()

  // The library shows it, with its badge, without a reload
  await page.getByRole('link', { name: 'Library' }).first().click()
  const card = page.getByRole('listitem').filter({ has: page.getByRole('link', { name: title }) })
  await expect(card.getByText('Signed')).toBeVisible()

  // Delete, after confirming
  await card.getByRole('link', { name: title }).click()
  await page.getByRole('button', { name: 'Delete' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Delete' }).click()

  await expect(page.getByText('Book deleted', { exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Library' })).toBeVisible()
  await expect(page.getByRole('link', { name: title })).toHaveCount(0)
})
