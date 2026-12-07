import { CircleHelpIcon, CloudOffIcon } from 'lucide-react'
import { useNavigate, useSearchParams } from 'react-router'
import { ApiError } from '@/api/client'
import { ErrorState, LoadingState } from '@/components/shared/PageStates'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { BookForm } from '@/features/books/components/BookForm'
import { useCreateCopy } from '@/features/books/hooks/useCopyMutations'
import { sourceLabels } from '@/features/books/labels'
import {
  editionChanged,
  emptyBook,
  fromEdition,
  toCopyInput,
  toEditionInput,
  type BookFormValues,
} from '@/features/books/schemas'
import { normalizeScan } from '@/features/bulk-add/normalizeScan'
import { IsbnLookupForm } from '@/features/lookup/components/IsbnLookupForm'
import { LookupPreview } from '@/features/lookup/components/LookupPreview'
import { useIsbnLookup, type Edition } from '@/features/lookup/hooks/useIsbnLookup'
import { toast } from '@/lib/toast'

/**
 * Add a book (route "/books/new", docs/SPEC.md 8.1 and 12.4): look it up by ISBN and confirm, or enter it
 * by hand. The ISBN being looked up lives in the URL (?isbn=…), so reload and back/forward keep the result.
 */
export function NewBookPage() {
  const navigate = useNavigate()
  const [searchParams, setSearchParams] = useSearchParams()
  const createCopy = useCreateCopy()

  // Only a valid ISBN from the URL is looked up; anything else is treated as no ISBN.
  const scan = normalizeScan(searchParams.get('isbn') ?? '')
  const isbn = scan.ok ? scan.isbn13 : null
  const lookup = useIsbnLookup(isbn)

  async function save(values: BookFormValues, initial: BookFormValues, edition?: Edition) {
    // mutateAsync returns a promise, so the form can await it: it stays "Saving…" until the server
    // answers, and a rejection (validation errors) lands back in the form.
    const copy = await createCopy.mutateAsync(
      edition
        ? {
            // A looked-up edition is already in the catalog: add a copy of it, with the user's
            // corrections to the edition only if they changed something.
            editionId: edition.id,
            editionVersion: edition.version,
            edition: editionChanged(values, initial) ? toEditionInput(values) : null,
            copy: toCopyInput(values),
          }
        : { edition: toEditionInput(values), copy: toCopyInput(values) },
    )
    toast({ title: 'Book added', description: copy.edition.title })
    await navigate(`/books/${copy.id}`)
  }

  /** The form for typing the details in, with the ISBN filled in when there is one. */
  const manualForm = (
    <BookForm
      // `key` remounts the form (and so re-reads its defaultValues) whenever the looked-up ISBN changes.
      key={`manual-${isbn ?? ''}`}
      defaultValues={{ ...emptyBook, isbn: isbn ?? '' }}
      submitLabel="Add book"
      cancelTo="/"
      onSubmit={(values, initial) => save(values, initial)}
    />
  )

  function result() {
    if (isbn === null) return manualForm
    if (lookup.isPending) return <LoadingState label={`Looking up ISBN ${isbn}…`} />
    if (lookup.isError) {
      return (
        <>
          <ErrorState
            title="The lookup failed"
            message={lookupErrorMessage(lookup.error)}
            onRetry={() => void lookup.refetch()}
          />
          {manualForm}
        </>
      )
    }

    const { outcome, edition, ownedCopies } = lookup.data
    if (outcome === 'Found' && edition) {
      return (
        <>
          <LookupPreview edition={edition} ownedCopies={ownedCopies} />
          <h2 className="font-heading text-lg font-semibold">Check the details and add your copy</h2>
          <BookForm
            key={`found-${edition.id}-${String(edition.version)}`}
            defaultValues={fromEdition(edition)}
            filledFrom={edition.source === 'Manual' ? undefined : sourceLabels[edition.source]}
            submitLabel={ownedCopies > 0 ? 'Add another copy' : 'Add book'}
            cancelTo="/"
            onSubmit={(values, initial) => save(values, initial, edition)}
          />
        </>
      )
    }

    return (
      <>
        {outcome === 'ProviderUnavailable' ? (
          <Alert>
            <CloudOffIcon />
            <AlertTitle>Couldn’t reach the book database</AlertTitle>
            <AlertDescription>
              <p>You can enter the details manually below, or try again in a moment.</p>
              <Button variant="outline" size="sm" className="mt-2" onClick={() => void lookup.refetch()}>
                Try again
              </Button>
            </AlertDescription>
          </Alert>
        ) : (
          <Alert>
            <CircleHelpIcon />
            <AlertTitle>No book found for ISBN {isbn}</AlertTitle>
            <AlertDescription>Check the number, or enter the details below.</AlertDescription>
          </Alert>
        )}
        {manualForm}
      </>
    )
  }

  return (
    <section aria-labelledby="new-book-heading" className="flex flex-col gap-6">
      <h1 id="new-book-heading" className="font-heading text-2xl font-semibold">
        Add a book
      </h1>
      <IsbnLookupForm
        key={isbn ?? ''}
        initialIsbn={isbn ?? ''}
        isLooking={isbn !== null && lookup.isFetching}
        onLookup={(isbn13) => {
          // Changing the URL is the whole action: the page re-renders with the new ?isbn=, and the lookup
          // query, keyed by it, runs. Each lookup is a history entry, so Back returns to the previous one.
          setSearchParams({ isbn: isbn13 })
        }}
      />
      {result()}
    </section>
  )
}

function lookupErrorMessage(error: Error): string {
  if (error instanceof ApiError) {
    const isbnErrors = error.problem.errors?.isbn
    return isbnErrors?.join(' ') ?? error.problem.detail ?? error.problem.title ?? error.message
  }
  return 'Check your connection and try again. You can also enter the details manually.'
}
