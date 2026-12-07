import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect } from 'react'
import { Controller, useForm } from 'react-hook-form'
import { SelectField } from '@/components/shared/SelectField'
import { TextField } from '@/components/shared/TextField'
import { FieldGroup } from '@/components/ui/field'
import { TagsInput } from '@/features/books/components/TagsField'
import { conditionLabels, optionsOf, readingStatusLabels } from '@/features/books/labels'
import { sessionDefaultsSchema, type SessionDefaults } from '@/features/bulk-add/schemas'

interface SessionDefaultsPanelProps {
  defaults: SessionDefaults
  onChange: (defaults: SessionDefaults) => void
}

/**
 * The session defaults (docs/SPEC.md 8.5.4): what every copy saved from this session gets. There is no
 * "Apply" button: each change goes straight into the session (and so into local storage). `mode: 'onChange'`
 * shows a field's error as soon as it is wrong; the page checks the defaults again before saving.
 */
export function SessionDefaultsPanel({ defaults, onChange }: SessionDefaultsPanelProps) {
  const form = useForm<SessionDefaults>({
    resolver: zodResolver(sessionDefaultsSchema),
    defaultValues: defaults,
    mode: 'onChange',
  })

  // form.subscribe calls back on every change without re-rendering this component. Subscribing is
  // synchronizing with something outside React's rendering (the form's own store), so it is an effect,
  // and the effect returns the unsubscribe function as its cleanup.
  useEffect(
    () =>
      form.subscribe({
        formState: { values: true },
        callback: ({ values }) => onChange(values),
      }),
    [form, onChange],
  )

  return (
    <form noValidate aria-label="Session defaults" onSubmit={(event) => event.preventDefault()}>
      <FieldGroup>
        <TextField form={form} name="location" label="Location" placeholder="e.g. Study, shelf 3" />
        <Controller
          control={form.control}
          name="tags"
          render={({ field }) => (
            <TagsInput
              value={field.value}
              onChange={field.onChange}
              onBlur={field.onBlur}
              inputRef={field.ref}
            />
          )}
        />
        <div className="grid gap-5 sm:grid-cols-2">
          <SelectField
            form={form}
            name="condition"
            label="Condition"
            options={optionsOf(conditionLabels)}
            emptyLabel="Not specified"
          />
          <SelectField
            form={form}
            name="readingStatus"
            label="Reading status"
            options={optionsOf(readingStatusLabels)}
            emptyLabel="Unread (default)"
          />
          <TextField
            form={form}
            name="acquisitionSource"
            label="Acquired from"
            placeholder="e.g. Library sale"
          />
          <TextField form={form} name="dateAcquired" label="Date acquired" type="date" />
        </div>
      </FieldGroup>
    </form>
  )
}
