import { expect, test, type Browser, type Page } from '@playwright/test'
import { hasThrowawayStack, signIn } from './helpers.ts'

/**
 * The admin screens end to end (docs/SPEC.md 7 and 12.4): invite someone, revoke an unused link, and
 * disable and enable an account. Runs only against a throwaway stack (see e2e/helpers.ts).
 */
test.skip(!hasThrowawayStack, 'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run against a throwaway stack.')

const password = 'admin-spec-password-1'

async function invite(page: Page, email: string, role?: 'Viewer' | 'Member' | 'Admin'): Promise<string> {
  await page.goto('/admin/invitations')
  await page.getByLabel('Email address').fill(email)
  if (role) await page.getByLabel('Role').selectOption(role)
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

test('re-invite someone whose invitation was revoked', async ({ page, browser }) => {
  const email = `again-${String(Date.now())}${String(Math.floor(Math.random() * 1000))}@verso.test`
  await signIn(page)
  const oldPath = await invite(page, email)
  const row = page.getByRole('table', { name: 'Invitations' }).getByRole('row', { name: new RegExp(email) })
  await row.getByRole('button', { name: `Revoke invitation for ${email}` }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Revoke' }).click()
  await expect(row).toContainText('Revoked')

  await row.getByRole('button', { name: `Re-invite ${email}` }).click()
  // The first invitation's banner is still on the page and says the same words: wait for the link to change.
  await expect(page.getByLabel('Invitation link')).not.toHaveValue(
    new RegExp(oldPath.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')),
  )
  const newPath = new URL(await page.getByLabel('Invitation link').inputValue())
  const invitee = await (await browser.newContext()).newPage()
  await invitee.goto(oldPath)
  await expect(invitee.getByText('This invitation has been revoked.')).toBeVisible()
  await invitee.goto(newPath.pathname + newPath.search)
  await expect(invitee.getByLabel('Password', { exact: true })).toBeVisible()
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

test('a Viewer sees no editing controls until an admin makes them a Member', async ({ page, browser }) => {
  const email = `viewer-${String(Date.now())}${String(Math.floor(Math.random() * 1000))}@verso.test`
  await signIn(page)
  const path = await invite(page, email, 'Viewer')
  const viewer = await (await browser.newContext()).newPage()
  await viewer.goto(path)
  await viewer.getByLabel('Password', { exact: true }).fill(password)
  await viewer.getByLabel('Confirm password').fill(password)
  await viewer.getByRole('button', { name: 'Create account' }).click()
  await expect(viewer.getByRole('heading', { name: 'Library' })).toBeVisible()
  await expect(viewer.getByRole('link', { name: 'Summary' })).toBeVisible()
  await expect(viewer.getByRole('link', { name: 'Add book' })).toHaveCount(0)
  await expect(viewer.getByRole('link', { name: 'Export' })).toHaveCount(0)

  // Typing an editing address sends a Viewer back to the library.
  await viewer.goto('/books/new')
  await expect(viewer.getByRole('heading', { name: 'Library' })).toBeVisible()
  await expect(viewer).toHaveURL(/\/$/)

  // The role change applies on their next request, without signing in again.
  await page.goto('/admin/users')
  await page.getByRole('combobox', { name: `Role for ${email}` }).selectOption('Member')
  await expect(page.getByText('Role changed', { exact: true })).toBeVisible()
  await viewer.reload()
  await expect(viewer.getByRole('link', { name: 'Add book' }).first()).toBeVisible()
})
