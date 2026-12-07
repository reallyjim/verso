import { expect, test } from '@playwright/test'

test('the API serves the SPA, and nothing violates the Content-Security-Policy', async ({ page }) => {
  // The browser reports CSP violations as console errors. (A signed-out visit also logs the expected
  // 401 from /api/auth/me as a failed resource load, which is fine.)
  const violations: string[] = []
  page.on('console', (message) => {
    if (message.type() === 'error' && message.text().includes('Content Security Policy'))
      violations.push(message.text())
  })

  await page.goto('/')

  await expect(page).toHaveTitle('Verso')
  await expect(page.getByRole('heading', { name: 'Sign in to Verso' })).toBeVisible()
  expect(violations).toEqual([])
})

test('deep links load the SPA', async ({ page }) => {
  await page.goto('/books/123')

  await expect(page).toHaveURL(/\/login\?returnTo=%2Fbooks%2F123$/)
  await expect(page.getByRole('heading', { name: 'Sign in to Verso' })).toBeVisible()
})

test('the health check answers', async ({ request }) => {
  const response = await request.get('/healthz')

  expect(response.ok()).toBe(true)
  expect(await response.text()).toBe('Healthy')
  // Kestrel's "Server" header is switched off (Program.cs).
  expect(response.headers().server).toBeUndefined()
})
