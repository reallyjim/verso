import { Link, useNavigate } from 'react-router'
import { Button } from '@/components/ui/button'
import { AuthCard } from '@/features/auth/components/AuthCard'
import { ChangePasswordForm } from '@/features/auth/components/ChangePasswordForm'
import { useMe } from '@/features/auth/hooks/useMe'

/** /change-password: required after the first admin's first sign-in, and available from the user menu. */
export function ChangePasswordPage() {
  const navigate = useNavigate()
  const me = useMe()
  const required = me.data?.mustChangePassword === true

  return (
    <AuthCard
      title={required ? 'Choose a new password' : 'Change password'}
      description={
        required ? 'Before you start, replace the initial password with one only you know.' : undefined
      }
    >
      <ChangePasswordForm
        onChanged={() => void navigate('/', { replace: true })}
        cancel={
          !required && (
            <Button variant="outline" asChild>
              <Link to="/">Cancel</Link>
            </Button>
          )
        }
      />
    </AuthCard>
  )
}
