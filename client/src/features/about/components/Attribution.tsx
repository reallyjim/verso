import { useAbout } from '@/features/about/hooks/useAbout'

/**
 * "Book data and covers from Open Library", with a link (docs/SPEC.md 10.5), plus Google Books when this
 * installation has a Google Books key. Until the answer arrives, or if it fails, Open Library alone is
 * named: it is always a source, and the footer is not worth an error state.
 */
export function Attribution() {
  const { data } = useAbout()
  return (
    <p className="text-xs text-muted-foreground">
      Book data and covers from{' '}
      <a href="https://openlibrary.org" className="underline underline-offset-4" rel="noreferrer">
        Open Library
      </a>
      {data?.googleBooksEnabled && (
        <>
          {' '}
          and{' '}
          <a href="https://books.google.com" className="underline underline-offset-4" rel="noreferrer">
            Google Books
          </a>
        </>
      )}
      .
    </p>
  )
}
