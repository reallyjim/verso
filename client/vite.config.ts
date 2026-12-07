import { fileURLToPath, URL } from 'node:url'
import babel from '@rolldown/plugin-babel'
import tailwindcss from '@tailwindcss/vite'
import react, { reactCompilerPreset } from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

// The API's URL during local development (src/Verso.Api/Properties/launchSettings.json, "http" profile).
const apiUrl = process.env.VERSO_API_URL ?? 'http://localhost:5259'

// https://vite.dev/config/
export default defineConfig({
  plugins: [
    react(),
    // React Compiler: memoizes components automatically, so we don't write useMemo/useCallback by hand.
    babel({ presets: [reactCompilerPreset()] }),
    tailwindcss(),
  ],
  resolve: {
    alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
  },
  server: {
    // The browser only ever talks to the Vite origin; Vite forwards API calls to ASP.NET Core.
    // One origin means cookies and anti-forgery behave exactly as in production.
    proxy: {
      '/api': apiUrl,
      '/healthz': apiUrl,
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    include: ['src/**/*.test.{ts,tsx}'],
    css: false,
  },
})
