import { zodResolver } from '@hookform/resolvers/zod'
import { SearchIcon } from 'lucide-react'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { TextField } from '@/components/shared/TextField'
import { Button } from '@/components/ui/button'
import { normalizeScan } from '@/features/bulk-add/normalizeScan'

// The ISBN is checked by the shared parser, so typing here behaves exactly like scanning in bulk add.
const lookupSchema = z.object({
  isbn: z.string().superRefine((value, ctx) => {
    const scan = normalizeScan(value)
    if (!scan.ok) ctx.addIssue({ code: 'custom', message: scan.message })
  }),
})

type LookupValues = z.infer<typeof lookupSchema>

interface IsbnLookupFormProps {
  initialIsbn: string
  isLooking: boolean
  /** Called with the cleaned-up ISBN-13 when the input is a valid ISBN. */
  onLookup: (isbn13: string) => void
}

/** The "Look up by ISBN" box at the top of the add page. A handheld scanner typing into it works too. */
export function IsbnLookupForm({ initialIsbn, isLooking, onLookup }: IsbnLookupFormProps) {
  const form = useForm<LookupValues>({
    resolver: zodResolver(lookupSchema),
    defaultValues: { isbn: initialIsbn },
  })

  const submit = form.handleSubmit(({ isbn }) => {
    const scan = normalizeScan(isbn)
    if (scan.ok) onLookup(scan.isbn13) // always true here: the schema ran the same check
  })

  return (
    <form
      onSubmit={(event) => void submit(event)}
      noValidate
      role="search"
      aria-label="Look up a book by ISBN"
      className="flex max-w-xl flex-col gap-2 sm:flex-row sm:items-start"
    >
      <TextField
        form={form}
        name="isbn"
        label="Look up by ISBN"
        // Not "numeric": an ISBN-10's check digit can be an X, which a phone's number pad does not have.
        inputMode="text"
        autoCapitalize="characters"
        spellCheck={false}
        autoComplete="off"
        description="Type or scan the ISBN from the back cover. We fill in the details for you."
        className="flex-1"
      />
      <Button type="submit" disabled={isLooking} className="sm:mt-[1.625rem]">
        <SearchIcon aria-hidden="true" />
        {isLooking ? 'Looking up…' : 'Look up'}
      </Button>
    </form>
  )
}
