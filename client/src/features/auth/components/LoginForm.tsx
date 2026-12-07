import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { FormAlert } from '@/components/shared/FormAlert'
import { TextField } from '@/components/shared/TextField'
import { Button } from '@/components/ui/button'
import { Field, FieldGroup } from '@/components/ui/field'
import { useLogin } from '@/features/auth/hooks/useAuthMutations'
import { loginSchema, type LoginValues } from '@/features/auth/schemas'
import { applyServerErrors } from '@/lib/form-errors'

/** Email and password. Calls onSignedIn after a successful sign-in. */
export function LoginForm({ onSignedIn }: { onSignedIn: () => void }) {
  // useForm owns the form's values and errors. The zodResolver runs loginSchema on submit and after each
  // change once a field has been touched.
  const form = useForm<LoginValues>({
    resolver: zodResolver(loginSchema),
    defaultValues: { email: '', password: '' },
  })
  const login = useLogin()
  // A message that isn't about one field, e.g. "Invalid email or password." Ephemeral UI state: useState.
  const [formError, setFormError] = useState<string | null>(null)

  const onSubmit = form.handleSubmit((values) => {
    setFormError(null)
    login.mutate(values, {
      onSuccess: onSignedIn,
      onError: (error) => {
        setFormError(applyServerErrors(error, form.setError, ['email', 'password']))
      },
    })
  })

  return (
    <form onSubmit={(event) => void onSubmit(event)} noValidate>
      <FieldGroup>
        <FormAlert message={formError} />
        <TextField form={form} name="email" label="Email" type="email" autoComplete="username" />
        <TextField
          form={form}
          name="password"
          label="Password"
          type="password"
          autoComplete="current-password"
        />
        <Field>
          <Button type="submit" disabled={login.isPending}>
            {login.isPending ? 'Signing in…' : 'Sign in'}
          </Button>
        </Field>
      </FieldGroup>
    </form>
  )
}
