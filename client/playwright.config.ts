import { defineConfig, devices } from '@playwright/test'

/**
 * End-to-end tests run against a running stack: `docker compose up` (http://localhost:8080) by default,
 * or another URL through E2E_BASE_URL. They do not start servers themselves.
 */
export default defineConfig({
  testDir: './e2e',
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: 'list',
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:8080',
    trace: 'on-first-retry',
  },
  projects: [
    // The sign-in tests need the admin's first sign-in (forced password change), so they run first;
    // the other tests then sign in with the password they chose.
    { name: 'auth', testMatch: /auth\.spec\.ts/, use: { ...devices['Desktop Chrome'] } },
    {
      name: 'chromium',
      testIgnore: /auth\.spec\.ts/,
      dependencies: ['auth'],
      use: { ...devices['Desktop Chrome'] },
    },
  ],
})
