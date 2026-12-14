import { useEffect } from 'react'
import { Navigate, Outlet } from 'react-router'
import { useCanEdit } from '@/features/auth/hooks/useCanEdit'
import { toast } from '@/lib/toast'

/**
 * A layout route around the pages that change data (add, bulk add, edit, export; docs/SPEC.md 12.4). A
 * Viewer who opens one by typing the address or following an old link is sent to the library with a
 * message. RequireAuth (above it) has already loaded the user. The API refuses the same requests with 403.
 */
export function RequireEditor() {
  const canEdit = useCanEdit()
  return canEdit ? <Outlet /> : <ViewerRedirect />
}

function ViewerRedirect() {
  // Showing a toast is a side effect on something outside React, so it belongs in an effect rather than
  // in the render. It runs once, when the redirect first appears.
  useEffect(() => {
    toast({
      title: 'View-only account',
      description: 'Your account can look at the library but not change it.',
    })
  }, [])

  return <Navigate to="/" replace />
}
