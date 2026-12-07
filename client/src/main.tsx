import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { App } from '@/app/App'
import { followSystemColorScheme } from '@/app/color-scheme'
import '@/styles/index.css'

followSystemColorScheme()

const rootElement = document.getElementById('root')
if (!rootElement) {
  throw new Error('index.html is missing the #root element.')
}

// StrictMode renders components twice in development to surface impure code early. It has no effect in production.
createRoot(rootElement).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
