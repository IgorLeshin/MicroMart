# MicroMart web

React SPA for the Catalog walking skeleton (Phase 1). Stack and rationale: [ADR-0018](../docs/adr/0018-frontend-stack.md).

```bash
npm install
npm run dev      # Vite dev server, proxies /api/v1 to the Gateway on :5291
npm run test      # Vitest + Testing Library + MSW
npm run lint      # ESLint
npm run build     # tsc -b && vite build
```

API types and the client (`src/shared/api/`) are generated from `docs/api/catalog.openapi.yaml` via `openapi-typescript`:

```bash
npx openapi-typescript ../docs/api/catalog.openapi.yaml -o src/shared/api/catalog.d.ts
```

Re-run this whenever the contract changes.
