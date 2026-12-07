import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { FormAlert } from '@/components/shared/FormAlert'
import { TextField } from '@/components/shared/TextField'
import { Button } from '@/components/ui/button'
import { Field, FieldGroup } from '@/components/ui/field'
import { useChangePassword } from '@/features/auth/hooks/useAuthMutations'
import { changePasswordSchema, type ChangePasswordValues } from '@/features/auth/schemas'
import { applyServerErrors } from '@/lib/form-errors'

export function ChangePasswordForm({
  onChanged,
  cancel,
}: {
  onChanged: () => void
  cancel?: React.ReactNode
}) {
  const form = useForm<ChangePasswordValues>({
    resolver: zodResolver(changePasswordSchema),
    defaultValues: { currentPassword: '', newPassword: '', confirmPassword: '' },
  })
  const changePassword = useChangePassword()
  const [formError, setFormError] = useState<string | null>(null)

  const onSubmit = form.handleSubmit(({ currentPassword, newPassword }) => {
    setFormError(null)
    changePassword.mutate(
      { currentPassword, newPassword },
      {
        onSuccess: onChanged,
        onError: (error) => {
          setFormError(applyServerErrors(error, form.setError, ['currentPassword', 'newPassword']))
        },
      },
    )
  })

  return (
    <form onSubmit={(event) => void onSubmit(event)} noValidate>
      <FieldGroup>
        <FormAlert message={formError} />
        <TextField
          form={form}
          name="currentPassword"
          label="Current password"
          type="password"
          autoComplete="current-password"
        />
        <TextField
          form={form}
          name="newPassword"
          label="New password"
          type="password"
          autoComplete="new-password"
          description="At least 12 characters. A few unrelated words make a good one."
        />
        <TextField
          form={form}
          name="confirmPassword"
          label="Confirm new password"
          type="password"
          autoComplete="new-password"
        />
        <Field>
          <Button type="submit" disabled={changePassword.isPending}>
            {changePassword.isPending ? 'Saving…' : 'Change password'}
          </Button>
          {cancel}
        </Field>
      </FieldGroup>
    </form>
  )
}
