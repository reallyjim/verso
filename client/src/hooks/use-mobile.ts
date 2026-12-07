import { useSyncExternalStore } from 'react'

const MOBILE_BREAKPOINT = 768
const query = `(max-width: ${MOBILE_BREAKPOINT - 1}px)`

// Edited from the shadcn original, which copied the media query into state from an effect (a lint error
// under the React Compiler rules). useSyncExternalStore is React's hook for reading a value that lives
// outside React (here, the browser's media query) and re-rendering when it changes.
function subscribe(onChange: () => void) {
  const mql = window.matchMedia(query)
  mql.addEventListener('change', onChange)
  return () => mql.removeEventListener('change', onChange)
}

export function useIsMobile() {
  return useSyncExternalStore(subscribe, () => window.matchMedia(query).matches)
}
