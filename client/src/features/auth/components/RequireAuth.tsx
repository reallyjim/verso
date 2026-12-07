import { Navigate, Outlet, useLocation } from 'react-router'
import { ErrorState, LoadingState } from '@/components/shared/PageStates'
import { useMe } from '@/features/auth/hooks/useMe'
import { loginPath } from '@/lib/return-to'

/**
 * A layout route that guards everything below it. Signed out: go to /login, remembering this page.
 * Password change pending: go to /change-password. Otherwise render the child route in <Outlet />.
 *
 * <Navigate> is a component that redirects when rendered: in React, even "go somewhere else" is
 * expressed as UI derived from state, not as an imperative call in an effect.
 */
export function RequireAuth() {
  const me = useMe()
  const location = useLocation()

  if (me.isPending) return <LoadingState />
  if (me.isError) {
    return (
      <main className="p-6">
        <ErrorState
          message="Verso could not reach the server. Check your connection."
          onRetry={() => void me.refetch()}
        />
      </main>
    )
  }
  if (!me.data) return <Navigate to={loginPath(location.pathname + location.search)} replace />
  if (me.data.mustChangePassword && location.pathname !== '/change-password') {
    return <Navigate to="/change-password" replace />
  }
  return <Outlet />
}
