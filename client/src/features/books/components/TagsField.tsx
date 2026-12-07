import { useId, useState, type KeyboardEvent } from 'react'
import { XIcon } from 'lucide-react'
import { Controller, type UseFormReturn } from 'react-hook-form'
import { Badge } from '@/components/ui/badge'
import { Field, FieldDescription, FieldLabel } from '@/components/ui/field'
import { Input } from '@/components/ui/input'
import { useTags } from '@/features/books/hooks/useCopies'
import type { BookFormValues } from '@/features/books/schemas'

/**
 * Free-form tags (docs/SPEC.md 5.2). Type a tag and press Enter or comma; existing tags are suggested by
 * the browser through a <datalist>. The list of tags is the form value; the half-typed text is ephemeral
 * UI state, so it lives in useState.
 */
export function TagsField({ form }: { form: UseFormReturn<BookFormValues> }) {
  const id = useId()
  const [draft, setDraft] = useState('')
  const suggestions = useTags().data ?? []

  return (
    <Controller
      control={form.control}
      name="tags"
      render={({ field }) => {
        const tags = field.value
        const add = (raw: string) => {
          const name = raw.replace(/\s+/g, ' ').trim()
          setDraft('')
          if (name === '' || tags.some((t) => t.toLowerCase() === name.toLowerCase())) return
          field.onChange([...tags, name])
        }
        const removeTag = (name: string) => {
          field.onChange(tags.filter((t) => t !== name))
        }
        const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
          if (event.key === 'Enter' || event.key === ',') {
            event.preventDefault() // Enter would otherwise submit the whole form
            add(draft)
          } else if (event.key === 'Backspace' && draft === '' && tags.length > 0) {
            removeTag(tags[tags.length - 1] ?? '')
          }
        }

        return (
          <Field>
            <FieldLabel htmlFor={id}>Tags</FieldLabel>
            {tags.length > 0 && (
              <ul aria-label="Tags on this book" className="flex flex-wrap gap-1">
                {tags.map((tag) => (
                  <li key={tag}>
                    <Badge variant="secondary" className="gap-1 pr-1">
                      {tag}
                      <button
                        type="button"
                        aria-label={`Remove tag ${tag}`}
                        className="rounded-sm hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring/50 focus-visible:outline-none"
                        onClick={() => {
                          removeTag(tag)
                        }}
                      >
                        <XIcon className="size-3" aria-hidden="true" />
                      </button>
                    </Badge>
                  </li>
                ))}
              </ul>
            )}
            <Input
              id={id}
              ref={field.ref}
              list={`${id}-suggestions`}
              value={draft}
              aria-describedby={`${id}-description`}
              onChange={(event) => {
                setDraft(event.target.value)
              }}
              onKeyDown={onKeyDown}
              onBlur={() => {
                add(draft)
                field.onBlur()
              }}
            />
            <datalist id={`${id}-suggestions`}>
              {suggestions
                .filter((s) => !tags.some((t) => t.toLowerCase() === s.toLowerCase()))
                .map((s) => (
                  <option key={s} value={s} />
                ))}
            </datalist>
            <FieldDescription id={`${id}-description`}>Press Enter or comma after each tag.</FieldDescription>
          </Field>
        )
      }}
    />
  )
}
