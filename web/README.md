# MicroMart web

React SPA for the Catalog walking skeleton (Phase 1). Stack and rationale: [ADR-0018](../docs/adr/0018-frontend-stack.md).

```bash
# --legacy-peer-deps: openapi-typescript declares a peer on TypeScript ^5.x,
# ahead of the TypeScript 6 used here; it's a codegen CLI, not part of the
# app bundle, so the mismatch doesn't affect runtime behavior.
npm install --legacy-peer-deps
npm run dev      # Vite dev server, proxies /api/v1 to the Gateway on :5291
npm run test      # Vitest + Testing Library + MSW
npm run test:e2e  # Playwright smoke test - needs `docker compose up` running first
npm run lint      # ESLint
npm run build     # tsc -b && vite build
```

API types and the client (`src/shared/api/`) are generated from the contracts in `docs/api/*.openapi.yaml` via `openapi-typescript`:

```bash
for s in catalog basket order inventory payment; do npx openapi-typescript ../docs/api/$s.openapi.yaml -o src/shared/api/$s.d.ts; done
```

Re-run this whenever the contract changes.
