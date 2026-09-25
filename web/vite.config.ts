import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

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
      // changeOrigin: false (not true, unlike /api/v1 above) - Gateway's
      // OIDC handler builds the redirect_uri it sends Keycloak from
      // Request.Host, exactly the nginx.conf bug proven live in prod mode
      // ($host silently dropping the port). changeOrigin: true would
      // rewrite Host to the proxy target ("localhost:5291") instead of
      // forwarding the browser's real origin, breaking login the same way
      // under `npm run dev` that the nginx fix closed for Compose. Verified
      // live: temporarily pointed this proxy at the running Compose
      // Gateway (:8080) with changeOrigin: false, ran a real login through
      // `npm run dev` - PAR/redirect_uri accepted, login completed.
      '/bff': {
        target: 'http://localhost:5291',
        changeOrigin: false,
      },
      // The OIDC handler's own callback paths (ASP.NET Core defaults) -
      // Keycloak redirects here directly, not under /bff/. See nginx.conf
      // for why these need their own proxy entry, not just a catch-all.
      '/signin-oidc': {
        target: 'http://localhost:5291',
        changeOrigin: false,
      },
      '/signout-callback-oidc': {
        target: 'http://localhost:5291',
        changeOrigin: false,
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
    coverage: {
      provider: 'v8',
      // main.tsx (bootstrap) and the generated OpenAPI client aren't
      // meaningfully unit-testable; src/test/** is test infrastructure,
      // not application code (CLAUDE.md's 80% threshold, NFR-TST-01).
      exclude: ['src/main.tsx', 'src/shared/api/catalog.d.ts', 'src/test/**'],
      thresholds: {
        lines: 80,
        statements: 80,
        functions: 80,
        branches: 80,
      },
    },
  },
});
