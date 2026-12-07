import '@testing-library/jest-dom/vitest'
import { cleanup, configure } from '@testing-library/react'
import { afterAll, afterEach, beforeAll, beforeEach, vi } from 'vitest'
import { clearToasts } from '@/lib/toast'
import { server } from '@/test/msw-server'
import { nodeUploadClasses } from '@/test/node-uploads'

const uploadClasses = await nodeUploadClasses()

// Pages are lazy-loaded; when many test files run in parallel, the first import of a page can take
// longer than Testing Library's default 1 s wait for findBy* queries.
configure({ asyncUtilTimeout: 5000 })

// MSW intercepts fetch calls in tests. Any request without a handler fails the test, so a test can
// never reach a real server by accident.
beforeAll(() => {
  server.listen({ onUnhandledFrame: 'error' })
})

beforeEach(() => {
  // The anti-forgery cookie the API would have set; the API client copies it into X-XSRF-TOKEN.
  document.cookie = 'XSRF-TOKEN=test-xsrf-token; path=/'
  // jsdom has no ResizeObserver; Radix's Checkbox measures itself with one.
  vi.stubGlobal(
    'ResizeObserver',
    class {
      observe() {}
      unobserve() {}
      disconnect() {}
    },
  )
  // File uploads: see node-uploads.ts.
  vi.stubGlobal('File', uploadClasses.File)
  vi.stubGlobal('Blob', uploadClasses.Blob)
  vi.stubGlobal('FormData', uploadClasses.FormData)
  // jsdom has no matchMedia; the sidebar uses it to detect phone-sized screens.
  vi.stubGlobal(
    'matchMedia',
    vi.fn((query: string) => ({
      matches: false,
      media: query,
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
    })),
  )
})

afterEach(() => {
  server.resetHandlers()
  clearToasts()
  cleanup()
  vi.unstubAllGlobals()
  // Saved bulk-add sessions and the mute switch must not leak from one test into the next.
  window.localStorage.clear()
})

afterAll(() => {
  server.close()
})
