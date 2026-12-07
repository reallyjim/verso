import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import type { components } from '@/api/generated/schema'
import { FormAlert } from '@/components/shared/FormAlert'
import { SelectField } from '@/components/shared/SelectField'
import { TextField } from '@/components/shared/TextField'
import { Button } from '@/components/ui/button'
import { Field, FieldGroup } from '@/components/ui/field'
import { useCreateInvitation } from '@/features/admin/hooks/useInvitations'
import { inviteSchema, roleLabels, type InviteValues } from '@/features/admin/schemas'
import { applyServerErrors } from '@/lib/form-errors'

type CreatedInvitation = components['schemas']['CreatedInvitation']

const roleOptions = Object.entries(roleLabels).map(([value, label]) => ({ value, label }))

/** Invite someone by email. On success the form clears and the parent shows the one-time link. */
export function InviteForm({ onCreated }: { onCreated: (created: CreatedInvitation) => void }) {
  const form = useForm<InviteValues>({
    resolver: zodResolver(inviteSchema),
    defaultValues: { email: '', role: 'Member' },
  })
  const create = useCreateInvitation()
  const [formError, setFormError] = useState<string | null>(null)

  const onSubmit = form.handleSubmit((values) => {
    setFormError(null)
    create.mutate(values, {
      onSuccess: (created) => {
        form.reset()
        onCreated(created)
      },
      onError: (error) => setFormError(applyServerErrors(error, form.setError, ['email', 'role'])),
    })
  })

  return (
    <form aria-label="Invite someone" noValidate onSubmit={(event) => void onSubmit(event)}>
      <FieldGroup>
        <FormAlert message={formError} />
        <div className="grid gap-5 sm:grid-cols-[minmax(0,2fr)_minmax(0,1fr)]">
          <TextField form={form} name="email" label="Email address" type="email" autoComplete="off" />
          <SelectField form={form} name="role" label="Role" options={roleOptions} />
        </div>
        <Field>
          <Button type="submit" disabled={create.isPending} className="w-fit">
            {create.isPending ? 'Creating…' : 'Create invitation'}
          </Button>
        </Field>
      </FieldGroup>
    </form>
  )
}
