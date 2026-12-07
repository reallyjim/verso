import { expect, test } from '@playwright/test'

test('the API serves the SPA at the root URL without console errors', async ({ page }) => {
  // Content-Security-Policy violations show up as console errors, so this also guards the CSP.
  const errors: string[] = []
  page.on('console', (message) => {
    if (message.type() === 'error') errors.push(message.text())
  })

  await page.goto('/')

  await expect(page).toHaveTitle('Verso')
  await expect(page.getByRole('heading', { name: 'Library' })).toBeVisible()
  expect(errors).toEqual([])
})

test('deep links load the SPA and show the not-found page', async ({ page }) => {
  await page.goto('/no/such/page')

  await expect(page.getByRole('heading', { name: 'Page not found' })).toBeVisible()
})

test('the health check answers', async ({ request }) => {
  const response = await request.get('/healthz')

  expect(response.ok()).toBe(true)
  expect(await response.text()).toBe('Healthy')
})
