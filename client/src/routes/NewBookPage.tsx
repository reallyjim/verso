import { useNavigate } from 'react-router'
import { BookForm } from '@/features/books/components/BookForm'
import { useCreateCopy } from '@/features/books/hooks/useCopyMutations'
import { emptyBook, toCopyInput, toEditionInput } from '@/features/books/schemas'
import { toast } from '@/lib/toast'

/** Add a book (route "/books/new") by entering its details. ISBN lookup is added in slice (e). */
export function NewBookPage() {
  const navigate = useNavigate()
  const createCopy = useCreateCopy()

  return (
    <section aria-labelledby="new-book-heading" className="flex flex-col gap-4">
      <h1 id="new-book-heading" className="font-heading text-2xl font-semibold">
        Add a book
      </h1>
      <BookForm
        defaultValues={emptyBook}
        submitLabel="Add book"
        cancelTo="/"
        onSubmit={async (values) => {
          // mutateAsync returns a promise, so the form can await it: it stays "Saving…" until the server
          // answers, and a rejection (validation errors) lands back in the form.
          const copy = await createCopy.mutateAsync({
            edition: toEditionInput(values),
            copy: toCopyInput(values),
          })
          toast({ title: 'Book added', description: copy.edition.title })
          await navigate(`/books/${copy.id}`)
        }}
      />
    </section>
  )
}
