import type { RouteObject } from 'react-router'
import { RootLayout } from '@/routes/RootLayout'
import { RouteErrorPage } from '@/routes/RouteErrorPage'

/**
 * The route table (docs/SPEC.md 12.4). It is a plain array so tests can mount it in a memory router.
 *
 * `lazy` loads a page's code only when it is first visited (route-level code splitting), which keeps the
 * initial JavaScript bundle small. Each page module exports a named component that we pick out here.
 */
export const routes: RouteObject[] = [
  {
    path: '/',
    element: <RootLayout />,
    // The top-level error boundary: any error thrown while rendering or loading a route lands here.
    errorElement: <RouteErrorPage />,
    children: [
      {
        index: true,
        lazy: { Component: async () => (await import('@/routes/LibraryPage')).LibraryPage },
      },
      {
        path: '*',
        lazy: { Component: async () => (await import('@/routes/NotFoundPage')).NotFoundPage },
      },
    ],
  },
]
