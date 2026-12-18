import type { RouteObject } from 'react-router'
import { AppShell } from '@/app/shell/AppShell'
import { RequireAdmin } from '@/features/admin/components/RequireAdmin'
import { RequireEditor } from '@/features/auth/components/RequireEditor'
import { RequireAuth } from '@/features/auth/components/RequireAuth'
import { RouteErrorPage } from '@/routes/RouteErrorPage'

/**
 * The route table (docs/SPEC.md 12.4), as a function so each router gets its own copy: React Router
 * edits route objects as it loads lazy pages, so two routers (e.g. two tests) must not share one array.
 *
 * Routes without a `path` are layout routes: they wrap their children (RequireAuth guards, AppShell adds
 * the sidebar) and render them in <Outlet />. `lazy` loads a page's code only when it is first visited
 * (route-level code splitting), which keeps the initial JavaScript bundle small.
 */
export const createRoutes = (): RouteObject[] => [
  {
    path: '/',
    // The top-level error boundary: any error thrown while rendering or loading a route lands here.
    errorElement: <RouteErrorPage />,
    children: [
      { path: 'login', lazy: { Component: async () => (await import('@/routes/LoginPage')).LoginPage } },
      {
        path: 'accept-invite',
        lazy: { Component: async () => (await import('@/routes/AcceptInvitePage')).AcceptInvitePage },
      },
      {
        element: <RequireAuth />,
        children: [
          {
            path: 'change-password',
            lazy: { Component: async () => (await import('@/routes/ChangePasswordPage')).ChangePasswordPage },
          },
          {
            element: <AppShell />,
            children: [
              {
                index: true,
                lazy: { Component: async () => (await import('@/routes/LibraryPage')).LibraryPage },
              },
              {
                path: 'books/:copyId',
                lazy: { Component: async () => (await import('@/routes/BookDetailPage')).BookDetailPage },
              },
              {
                // Pages that change data or export it: Viewers are sent back to the library (the API says 403).
                element: <RequireEditor />,
                children: [
                  {
                    path: 'books/new',
                    lazy: { Component: async () => (await import('@/routes/NewBookPage')).NewBookPage },
                  },
                  {
                    path: 'books/bulk',
                    lazy: { Component: async () => (await import('@/routes/BulkAddPage')).BulkAddPage },
                  },
                  {
                    path: 'books/:copyId/edit',
                    lazy: { Component: async () => (await import('@/routes/EditBookPage')).EditBookPage },
                  },
                  {
                    path: 'attention',
                    lazy: { Component: async () => (await import('@/routes/AttentionPage')).AttentionPage },
                  },
                  {
                    path: 'trash',
                    lazy: { Component: async () => (await import('@/routes/TrashPage')).TrashPage },
                  },
                  {
                    path: 'export',
                    lazy: { Component: async () => (await import('@/routes/ExportPage')).ExportPage },
                  },
                ],
              },
              {
                path: 'summary',
                lazy: { Component: async () => (await import('@/routes/SummaryPage')).SummaryPage },
              },
              {
                // Guards the admin pages; the API checks the role again on every request.
                path: 'admin',
                element: <RequireAdmin />,
                children: [
                  {
                    path: 'users',
                    lazy: { Component: async () => (await import('@/routes/AdminUsersPage')).AdminUsersPage },
                  },
                  {
                    path: 'tags',
                    lazy: { Component: async () => (await import('@/routes/AdminTagsPage')).AdminTagsPage },
                  },
                  {
                    path: 'activity',
                    lazy: { Component: async () => (await import('@/routes/ActivityPage')).ActivityPage },
                  },
                  {
                    path: 'invitations',
                    lazy: {
                      Component: async () =>
                        (await import('@/routes/AdminInvitationsPage')).AdminInvitationsPage,
                    },
                  },
                ],
              },
              {
                path: '*',
                lazy: { Component: async () => (await import('@/routes/NotFoundPage')).NotFoundPage },
              },
            ],
          },
        ],
      },
    ],
  },
]
