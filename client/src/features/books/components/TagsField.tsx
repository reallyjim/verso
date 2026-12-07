import { useId, useState, type KeyboardEvent, type Ref } from 'react'
import { XIcon } from 'lucide-react'
import { Controller, type UseFormReturn } from 'react-hook-form'
import { Badge } from '@/components/ui/badge'
import { Field, FieldDescription, FieldLabel } from '@/components/ui/field'
import { Input } from '@/components/ui/input'
import { useTags } from '@/features/books/hooks/useCopies'
import type { BookFormValues } from '@/features/books/schemas'

/**
 * Free-form tags (docs/SPEC.md 5.2) for the book form. React Hook Form's <Controller> adapts the controlled
 * TagsInput below to the form: it passes the current list in and takes the new list back.
 */
export function TagsField({ form }: { form: UseFormReturn<BookFormValues> }) {
  return (
    <Controller
      control={form.control}
      name="tags"
      render={({ field }) => (
        <TagsInput value={field.value} onChange={field.onChange} onBlur={field.onBlur} inputRef={field.ref} />
      )}
    />
  )
}

interface TagsInputProps {
  value: string[]
  onChange: (tags: string[]) => void
  onBlur?: () => void
  inputRef?: Ref<HTMLInputElement>
  label?: string
}

/**
 * Type a tag and press Enter or comma; existing tags are suggested by the browser through a <datalist>.
 * A *controlled* component: the list of tags comes in as `value` and changes go out through `onChange`, so
 * any form (the book form, the bulk-add session defaults) can hold it. The half-typed text is ephemeral UI
 * state, so it lives in useState here.
 */
export function TagsInput({ value: tags, onChange, onBlur, inputRef, label = 'Tags' }: TagsInputProps) {
  const id = useId()
  const [draft, setDraft] = useState('')
  const suggestions = useTags().data ?? []

  const add = (raw: string) => {
    const name = raw.replace(/\s+/g, ' ').trim()
    setDraft('')
    if (name === '' || tags.some((t) => t.toLowerCase() === name.toLowerCase())) return
    onChange([...tags, name])
  }
  const removeTag = (name: string) => {
    onChange(tags.filter((t) => t !== name))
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
      <FieldLabel htmlFor={id}>{label}</FieldLabel>
      {tags.length > 0 && (
        <ul aria-label={`${label} chosen`} className="flex flex-wrap gap-1">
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
        ref={inputRef}
        list={`${id}-suggestions`}
        value={draft}
        aria-describedby={`${id}-description`}
        onChange={(event) => {
          setDraft(event.target.value)
        }}
        onKeyDown={onKeyDown}
        onBlur={() => {
          add(draft)
          onBlur?.()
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
}
