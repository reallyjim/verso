import { expect, test, type Page } from '@playwright/test'

/**
 * Sign-in, the first-run password change, invitations and session expiry, end to end.
 *
 * These tests change data (the admin's password, new accounts), so run them only against a throwaway
 * stack whose ADMIN_EMAIL / ADMIN_INITIAL_PASSWORD you pass in as E2E_ADMIN_EMAIL / E2E_ADMIN_PASSWORD.
 * They are skipped when those variables are not set. See README, "Tests".
 */
const adminEmail = process.env.E2E_ADMIN_EMAIL ?? ''
const initialPassword = process.env.E2E_ADMIN_PASSWORD ?? ''
// Derived, not random: Playwright may load this file again in a new worker after a failure.
const newPassword = `${initialPassword}-changed`

test.describe.configure({ mode: 'serial' })
test.skip(
  !adminEmail || !initialPassword,
  'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run against a throwaway stack.',
)

async function signIn(page: Page, email: string, password: string) {
  await page.getByLabel('Email').fill(email)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
}

test('the first admin signs in and must choose a new password', async ({ page }) => {
  await page.goto('/')
  await signIn(page, adminEmail, initialPassword)

  await expect(page.getByRole('heading', { name: 'Choose a new password' })).toBeVisible()
  await page.getByLabel('Current password').fill(initialPassword)
  await page.getByLabel('New password', { exact: true }).fill(newPassword)
  await page.getByLabel('Confirm new password').fill(newPassword)
  await page.getByRole('button', { name: 'Change password' }).click()

  await expect(page.getByRole('heading', { name: 'Library' })).toBeVisible()
})

test('logging out and back in with the new password', async ({ page }) => {
  await page.goto('/login')
  await signIn(page, adminEmail, newPassword)
  await expect(page.getByRole('heading', { name: 'Library' })).toBeVisible()

  await page.getByRole('button', { name: 'Account menu' }).click()
  await page.getByRole('menuitem', { name: 'Log out' }).click()

  await expect(page.getByRole('heading', { name: 'Sign in to Verso' })).toBeVisible()
  await page.goto('/')
  await expect(page).toHaveURL(/\/login$/)
})

test('an invitation link creates an account once', async ({ page, browser }) => {
  // The admin screens arrive in a later slice; create the invitation through the API, as the SPA would.
  await page.goto('/login')
  await signIn(page, adminEmail, newPassword)
  await expect(page.getByRole('heading', { name: 'Library' })).toBeVisible()
  const invitee = `reader-${String(Date.now())}@verso.test`
  const link = await page.evaluate(async (email) => {
    const token = decodeURIComponent(
      document.cookie
        .split('; ')
        .find((c) => c.startsWith('XSRF-TOKEN='))
        ?.slice(11) ?? '',
    )
    const response = await fetch('/api/admin/invitations', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-XSRF-TOKEN': token },
      body: JSON.stringify({ email, role: 'Member' }),
    })
    return ((await response.json()) as { link: string }).link
  }, invitee)
  const path = new URL(link).pathname + new URL(link).search

  // The invitee, in a separate browser session.
  const inviteeContext = await browser.newContext()
  const inviteePage = await inviteeContext.newPage()
  await inviteePage.goto(path)
  await expect(inviteePage.getByText(invitee)).toBeVisible()
  await inviteePage.getByLabel('Password', { exact: true }).fill('reader-password-123')
  await inviteePage.getByLabel('Confirm password').fill('reader-password-123')
  await inviteePage.getByRole('button', { name: 'Create account' }).click()
  await expect(inviteePage.getByRole('heading', { name: 'Library' })).toBeVisible()
  await expect(inviteePage.getByRole('button', { name: 'Account menu' })).toContainText(invitee)

  // The same link cannot be used again.
  const again = await browser.newContext()
  const againPage = await again.newPage()
  await againPage.goto(path)
  await expect(againPage.getByText(/This invitation has already been used\./)).toBeVisible()
  await inviteeContext.close()
  await again.close()
})

test('an expired session returns to the same page after signing in again', async ({ page, context }) => {
  await page.goto('/login')
  await signIn(page, adminEmail, newPassword)
  await expect(page.getByRole('heading', { name: 'Library' })).toBeVisible()
  await page.goto('/some/deep/page')
  await expect(page.getByRole('heading', { name: 'Page not found' })).toBeVisible()

  // Losing the cookie is what the browser sees when the session expires.
  await context.clearCookies({ name: 'verso.auth' })
  await page.reload()

  await expect(page).toHaveURL(/\/login\?returnTo=%2Fsome%2Fdeep%2Fpage$/)
  await signIn(page, adminEmail, newPassword)
  await expect(page).toHaveURL(/\/some\/deep\/page$/)
})
