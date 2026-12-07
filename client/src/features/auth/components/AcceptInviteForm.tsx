import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { FormAlert } from '@/components/shared/FormAlert'
import { TextField } from '@/components/shared/TextField'
import { Button } from '@/components/ui/button'
import { Field, FieldGroup } from '@/components/ui/field'
import { useAcceptInvite } from '@/features/auth/hooks/useAuthMutations'
import { acceptInviteSchema, type AcceptInviteValues } from '@/features/auth/schemas'
import { applyServerErrors } from '@/lib/form-errors'

export function AcceptInviteForm({
  token,
  email,
  onAccepted,
}: {
  token: string
  email: string
  onAccepted: () => void
}) {
  const form = useForm<AcceptInviteValues>({
    resolver: zodResolver(acceptInviteSchema),
    defaultValues: { password: '', confirmPassword: '' },
  })
  const acceptInvite = useAcceptInvite()
  const [formError, setFormError] = useState<string | null>(null)

  const onSubmit = form.handleSubmit(({ password }) => {
    setFormError(null)
    acceptInvite.mutate(
      { token, password },
      {
        onSuccess: onAccepted,
        onError: (error) => {
          setFormError(applyServerErrors(error, form.setError, ['password']))
        },
      },
    )
  })

  return (
    <form onSubmit={(event) => void onSubmit(event)} noValidate>
      <FieldGroup>
        <FormAlert message={formError} />
        {/* Hidden username field: lets password managers save the new password against this email. */}
        <input type="email" name="username" autoComplete="username" value={email} readOnly hidden />
        <TextField
          form={form}
          name="password"
          label="Password"
          type="password"
          autoComplete="new-password"
          description="At least 12 characters. A few unrelated words make a good one."
        />
        <TextField
          form={form}
          name="confirmPassword"
          label="Confirm password"
          type="password"
          autoComplete="new-password"
        />
        <Field>
          <Button type="submit" disabled={acceptInvite.isPending}>
            {acceptInvite.isPending ? 'Creating your account…' : 'Create account'}
          </Button>
        </Field>
      </FieldGroup>
    </form>
  )
}
