import { expect, test, type Page } from '@playwright/test'
import { hasThrowawayStack, signIn } from './helpers.ts'

/**
 * The Summary page end to end (docs/SPEC.md 12.6 and 17, acceptance criteria 29 to 33): it reflects books as
 * they are added, and a figure on it opens the library with the matching filter, where the count agrees.
 *
 * It adds a book, so it runs only against a throwaway stack (see e2e/helpers.ts). Other specs add books to
 * the same library, so nothing here assumes the whole page's numbers: it reads the figure it needs and
 * compares it with what the library shows for the same filter.
 */
test.skip(!hasThrowawayStack, 'Set E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD to run against a throwaway stack.')

async function addSignedBook(page: Page, title: string) {
  await page.goto('/books/new')
  await page.getByLabel('Title', { exact: true }).fill(title)
  await page.getByLabel('Contributor 1', { exact: true }).fill('Odile Marchetti')
  await page.getByLabel('Year published').fill('1953')
  await page.getByLabel('Signed', { exact: true }).check()
  await page.getByRole('button', { name: 'Add book' }).click()
  await expect(page.getByRole('heading', { name: title, level: 1 })).toBeVisible()
}

/** "1950s: 3" → 3. */
async function countOf(page: Page, link: string | RegExp) {
  const text = (await page.getByRole('link', { name: link }).innerText()).trim()
  return Number(text.split(':').pop())
}

test('the summary shows a new book, and an era links to a library list with the same count', async ({
  page,
}) => {
  const title = `Summary Atlas ${String(Date.now())}`
  await signIn(page)

  await addSignedBook(page, title)

  // Back on the Summary page (a fresh visit, as after any change), the book is in the figures
  await page.getByRole('link', { name: 'Summary' }).click()
  const eras = page.getByRole('region', { name: 'Books by era' })
  await expect(eras.getByRole('link', { name: /^1950s: \d+$/ })).toBeVisible()
  const decade = await countOf(page, /^1950s: \d+$/)
  expect(decade).toBeGreaterThanOrEqual(1)
  // The row's link is named by title and author; the generated placeholder repeats the title as decoration.
  await expect(
    page
      .getByRole('region', { name: 'Signed books' })
      .getByRole('link', { name: `${title} Odile Marchetti` }),
  ).toBeVisible()

  // The era opens the library for 1950 to 1959, and the count there is the figure on the Summary page
  await eras.getByRole('link', { name: /^1950s: \d+$/ }).click()
  await expect(page).toHaveURL(/yearFrom=1950&yearTo=1959/)
  await expect(page.getByText(decade === 1 ? '1 match' : `${String(decade)} matches`)).toBeVisible()

  // "View all signed" does the same for signed copies
  await page.goto('/summary')
  await page.getByRole('link', { name: 'View all signed' }).click()
  await expect(page).toHaveURL(/signed=true/)
  // A card has more than one link to the book (cover and title); any of them proves it is listed.
  await expect(page.getByRole('link', { name: title }).first()).toBeVisible()
})
