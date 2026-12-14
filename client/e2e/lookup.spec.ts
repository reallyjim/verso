import { expect, test } from '@playwright/test'
import { expectLoadedImage, hasThrowawayStack, signIn } from './helpers.ts'

/**
 * Add by ISBN, end to end (docs/SPEC.md 17 and 18.3-18.5), with the provider stubbed: the throwaway stack
 * points OPENLIBRARY_BASE_URL at a static server holding the recorded responses in tests/fixtures (see
 * README, "Tests"). Never run against the real Open Library, so it also needs E2E_STUBBED_LOOKUP=1.
 */
test.skip(
  !hasThrowawayStack || process.env.E2E_STUBBED_LOOKUP !== '1',
  'Set E2E_STUBBED_LOOKUP=1 and run against a throwaway stack with the stub book server.',
)

test('look up an ISBN, add the book, and be warned when adding it again', async ({ page }) => {
  await signIn(page)
  await page.getByRole('link', { name: 'Add book' }).first().click()

  await page.getByLabel('Look up by ISBN', { exact: true }).fill('978-0-547-92822-7')
  await page.getByRole('button', { name: 'Look up' }).click()

  const preview = page.getByRole('region', { name: /The Hobbit/ })
  await expect(preview.getByText('From Open Library')).toBeVisible()
  // A paragraph: until the cover arrives, the placeholder draws the author's name too.
  await expect(preview.getByRole('paragraph').filter({ hasText: 'J.R.R. Tolkien' })).toBeVisible()
  await expectLoadedImage(preview.getByRole('img', { name: 'Cover of The Hobbit' })) // downloaded and stored by the API
  await expect(page.getByLabel('Title', { exact: true })).toHaveValue('The Hobbit')
  await expect(page.getByLabel('Pages', { exact: true })).toHaveValue('300')
  await expect(page).toHaveURL(/\?isbn=9780547928227$/)

  await page.getByLabel('Location', { exact: true }).fill('Living room')
  await page.getByRole('button', { name: /^Add (book|another copy)$/ }).click()
  await expect(page.getByRole('heading', { name: 'The Hobbit', level: 1 })).toBeVisible()
  await expect(page.getByText('Living room')).toBeVisible()
  await expectLoadedImage(page.getByRole('img', { name: 'Cover of The Hobbit' }))
  await expect(page.getByText('Cover: Open Library')).toBeVisible() // the source of the cover (docs/SPEC.md 10.6)

  // The library menu's "Find missing covers" has nothing to do: this book has its cover.
  await page.goto('/')
  await page.getByRole('button', { name: 'More library actions' }).click()
  await page.getByRole('menuitem', { name: 'Find missing covers' }).click()
  await expect(page.getByText('No missing covers to look for', { exact: true })).toBeVisible()

  // The second lookup comes from the catalog and warns about the copy we now own.
  await page.goto('/books/new?isbn=054792822X')
  await expect(page.getByText('You already own this edition')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Add another copy' })).toBeEnabled()
})

test('an ISBN no provider knows opens the manual form with the ISBN filled in', async ({ page }) => {
  await signIn(page)
  await page.goto('/books/new')

  await page.getByLabel('Look up by ISBN', { exact: true }).fill('9798999999993')
  await page.getByRole('button', { name: 'Look up' }).click()

  await expect(page.getByText('No book found for ISBN 9798999999993')).toBeVisible()
  await expect(page.getByLabel('ISBN', { exact: true })).toHaveValue('9798999999993')
  await expect(page.getByLabel('Title', { exact: true })).toHaveValue('')
})
