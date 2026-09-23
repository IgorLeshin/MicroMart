import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      // Dev-only: the Gateway runs separately (`dotnet run` on :5291) and
      // is the only thing the SPA ever talks to (NFR-ARC-02). In prod, the
      // nginx image built for this app does the equivalent proxying.
      '/api/v1': {
        target: 'http://localhost:5291',
        changeOrigin: true,
      },
    },
  },
  test: {
    // Playwright owns e2e/*.spec.ts (its own `test()` global conflicts with
    // Vitest's) - only src/ holds Vitest specs.
    include: ['src/**/*.{test,spec}.{ts,tsx}'],
    environment: 'jsdom',
    // jsdom's fetch needs an absolute base to resolve the client's relative
    // baseUrl ('/api/v1') against - without this, requests throw "Invalid URL"
    // before MSW ever sees them.
    environmentOptions: { jsdom: { url: 'http://localhost/' } },
    globals: true,
    setupFiles: ['./src/test/setup.ts'],
  },
})
