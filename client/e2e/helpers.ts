import { expect, type Locator, type Page } from '@playwright/test'

/**
 * Shared by the specs that change data (books, lookup). They run only against a throwaway stack
 * (E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD; see README, "Tests").
 */
export const adminEmail = process.env.E2E_ADMIN_EMAIL ?? ''
const initialPassword = process.env.E2E_ADMIN_PASSWORD ?? ''
const changedPassword = `${initialPassword}-changed`

export const hasThrowawayStack = Boolean(adminEmail && initialPassword)

/**
 * Signs in as the admin with the password auth.spec.ts chose, or does the first-run password change itself
 * when auth.spec.ts has not run on this stack (e.g. `--project chromium`).
 */
export async function signIn(page: Page) {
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

/** Waits until an <img> has actually loaded a picture (not just rendered the element). */
export async function expectLoadedImage(image: Locator) {
  await expect(image).toBeVisible()
  await expect
    .poll(() => image.evaluate((element: HTMLImageElement) => element.naturalWidth))
    .toBeGreaterThan(0)
}

/** A small JPEG to upload: the generated stand-in cover from the backend test fixtures. */
export const samplePhoto = new URL(
  '../../tests/fixtures/openlibrary/covers/b/isbn/9780547928227-L.jpg',
  import.meta.url,
).pathname
