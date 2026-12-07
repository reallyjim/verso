import { expect, test, type Browser, type Page } from '@playwright/test'
import { hasThrowawayStack, signIn } from './helpers.ts'

/**
 * The admin screens end to end (docs/SPEC.md 7 and 12.4): invite someone, revoke an unused link, and
 * disable and enable an account. Runs only against a throwaway stack (see e2e/helpers.ts).
 */
test.skip(!hasThrowawayStack, 'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run against a throwaway stack.')

const password = 'admin-spec-password-1'

async function invite(page: Page, email: string): Promise<string> {
  await page.goto('/admin/invitations')
  await page.getByLabel('Email address').fill(email)
  await page.getByRole('button', { name: 'Create invitation' }).click()
  await expect(page.getByText(`Invitation for ${email} created`)).toBeVisible()
  const link = new URL(await page.getByLabel('Invitation link').inputValue())
  return link.pathname + link.search
}

/** Signs in as someone else in a separate browser session; returns that page. */
async function signInElsewhere(browser: Browser, email: string) {
  const page = await (await browser.newContext()).newPage()
  await page.goto('/login')
  await page.getByLabel('Email').fill(email)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
  return page
}

test('revoke an unused invitation', async ({ page, browser }) => {
  // Random digits too: parallel workers can start in the same millisecond.
  const email = `revoked-${String(Date.now())}${String(Math.floor(Math.random() * 1000))}@verso.test`
  await signIn(page)
  const path = await invite(page, email)

  const row = page.getByRole('table', { name: 'Invitations' }).getByRole('row', { name: new RegExp(email) })
  await row.getByRole('button', { name: `Revoke invitation for ${email}` }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Revoke' }).click()
  await expect(row).toContainText('Revoked')

  const invitee = await (await browser.newContext()).newPage()
  await invitee.goto(path)
  await expect(invitee.getByText('This invitation has been revoked.')).toBeVisible()
})

test('disable an account, so it cannot sign in, then enable it again', async ({ page, browser }) => {
  const email = `disabled-${String(Date.now())}${String(Math.floor(Math.random() * 1000))}@verso.test`
  await signIn(page)
  const path = await invite(page, email)
  const invitee = await (await browser.newContext()).newPage()
  await invitee.goto(path)
  await invitee.getByLabel('Password', { exact: true }).fill(password)
  await invitee.getByLabel('Confirm password').fill(password)
  await invitee.getByRole('button', { name: 'Create account' }).click()
  await expect(invitee.getByRole('heading', { name: 'Library' })).toBeVisible()

  // Disable
  await page.getByRole('link', { name: 'Users' }).click()
  const row = page.getByRole('row', { name: new RegExp(email) })
  await row.getByRole('button', { name: `Disable ${email}` }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Disable' }).click()
  await expect(row).toContainText('Disabled')
  const refused = await signInElsewhere(browser, email)
  await expect(refused.getByText('Invalid email or password.')).toBeVisible()

  // Enable
  await row.getByRole('button', { name: `Enable ${email}` }).click()
  await expect(row).toContainText('Active')
  const allowed = await signInElsewhere(browser, email)
  await expect(allowed.getByRole('heading', { name: 'Library' })).toBeVisible()
  // A member sees no admin links.
  await expect(allowed.getByRole('link', { name: 'Users' })).toHaveCount(0)
})
