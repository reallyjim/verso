import { expect, test } from '@playwright/test'
import { expectLoadedImage, hasThrowawayStack, samplePhoto, signIn } from './helpers.ts'

/**
 * Manual add, edit with a signed note, a photo, and delete (docs/SPEC.md 17), end to end.
 *
 * Like auth.spec.ts, this changes data, so it runs only against a throwaway stack (see e2e/helpers.ts).
 */
test.skip(!hasThrowawayStack, 'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run against a throwaway stack.')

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

  // The book is signed, so it can have a picture of the signature page (separate from the cover)
  await page.getByLabel('Picture of the signature page', { exact: true }).setInputFiles(samplePhoto)
  await expect(page.getByText('Signature image added', { exact: true })).toBeVisible()
  await expectLoadedImage(page.getByRole('img', { name: `Signature page of ${title}` }))

  // Add a photo of the copy; it replaces the placeholder cover
  await page.getByLabel('Photo of your copy', { exact: true }).setInputFiles(samplePhoto)
  await expect(page.getByText('Photo added', { exact: true })).toBeVisible()
  await expectLoadedImage(page.getByRole('img', { name: `Cover of ${title}` }))

  // The library shows it, with its badge and photo, without a reload
  await page.getByRole('link', { name: 'Library' }).first().click()
  const card = page.getByRole('listitem').filter({ has: page.getByRole('link', { name: title }) })
  await expect(card.getByText('Signed')).toBeVisible()
  await expectLoadedImage(card.getByRole('img', { name: `Cover of ${title}` }))

  // Delete, after confirming
  await card.getByRole('link', { name: title }).click()
  await page.getByRole('button', { name: 'Delete' }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Delete' }).click()

  await expect(page.getByText('Book deleted', { exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Library' })).toBeVisible()
  await expect(page.getByRole('link', { name: title })).toHaveCount(0)
})
