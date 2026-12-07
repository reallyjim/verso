import { Link, Outlet } from 'react-router'
import { Button } from '@/components/ui/button'
import { useMe } from '@/features/auth/hooks/useMe'

/**
 * A layout route around the admin pages. RequireAuth (above it) has already loaded the signed-in user, so
 * this only checks the role. The API enforces the same rule on every admin endpoint; this just spares a
 * member a page of errors (docs/SPEC.md 12.4: admin routes are hidden from non-admins).
 */
export function RequireAdmin() {
  const me = useMe().data
  if (me?.roles.includes('Admin')) return <Outlet />

  return (
    <section aria-labelledby="forbidden-heading" className="space-y-4">
      <h1 id="forbidden-heading" className="font-heading text-2xl font-semibold">
        Admins only
      </h1>
      <p className="text-muted-foreground">You need to be an admin to see this page.</p>
      <Button asChild variant="outline">
        <Link to="/">Back to the library</Link>
      </Button>
    </section>
  )
}
