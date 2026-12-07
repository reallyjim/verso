import { Navigate, useNavigate, useSearchParams } from 'react-router'
import { AuthCard } from '@/features/auth/components/AuthCard'
import { LoginForm } from '@/features/auth/components/LoginForm'
import { useMe } from '@/features/auth/hooks/useMe'
import { safeReturnTo } from '@/lib/return-to'

/** /login. After signing in, returns to the page in ?returnTo= (docs/SPEC.md 12.4). */
export function LoginPage() {
  const [searchParams] = useSearchParams()
  const returnTo = safeReturnTo(searchParams.get('returnTo'))
  const navigate = useNavigate()
  const me = useMe()

  // Already signed in (e.g. the back button): don't show the form again.
  if (me.data) return <Navigate to={returnTo} replace />

  return (
    <AuthCard title="Sign in to Verso">
      <LoginForm onSignedIn={() => void navigate(returnTo, { replace: true })} />
    </AuthCard>
  )
}
