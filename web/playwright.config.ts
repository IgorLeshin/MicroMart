import { defineConfig, devices } from '@playwright/test';

export default defineConfig({
  testDir: './e2e',
  fullyParallel: true,
  // Every worker's browser traffic collapses onto the same IP bucket at
  // the Gateway's rate limiter (NFR-SEC-03, GatewayRateLimits.PermitLimit
  // = 100/10s - deliberately sized for one real session, not N synthetic
  // parallel ones sharing a test-runner IP). Proven live: the default
  // worker count (one per CPU core) intermittently drove real 429s once
  // admin.spec.ts's heavier login+CRUD flow joined the suite - and 2
  // workers still wasn't reliably safe either, because TanStack Query's
  // own retry-with-backoff (see GatewayRateLimits.cs's comment on this
  // exact self-reinforcing lockout pattern) turns any overlap between two
  // such flows into more requests, not fewer. 1 worker removes that
  // cross-test contention within a single suite run rather than inflating
  // a production security control to chase CI parallelism - verified over
  // several isolated full-suite runs, each spaced past the 10s window, all
  // green. (Rerunning the whole suite repeatedly with no gap between runs
  // can still exhaust the same 10s budget across runs, same as a real user
  // refreshing the site in a tight loop would - that's the limiter working
  // as designed, not something to engineer around here.)
  workers: 1,
  reporter: 'list',
  use: {
    // Points at the `web` service published by docker-compose (NFR-ARC-02:
    // this is the one origin the browser ever talks to; the compose stack
    // must already be up, this config doesn't start it).
    baseURL: process.env.PLAYWRIGHT_BASE_URL ?? 'http://localhost:3000',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
});
