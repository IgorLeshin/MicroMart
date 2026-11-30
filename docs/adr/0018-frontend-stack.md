# ADR-0018: Frontend stack (React SPA)

- Status: Accepted (2026-09-22)
- Date: 2026-09-21
- Related: ADR-0012, ADR-0014, FR-WEB-01…03, NFR-TST-02
- Translated to English: 2026-11-29 (ADR-0023)

## Context

The project's goal is microservices, not the frontend, so the stack must be common, light and not take much effort. The frontend should benefit from contract-first: API types are generated from OpenAPI.

## Decision (proposal)

| Area | Choice | Notes |
|------|--------|-------|
| Build | **Vite + React + TypeScript** (`strict`) | |
| Package manager | **npm** | Already installed, good enough |
| Routing | **React Router** | |
| Server state | **TanStack Query** | Cache, retries, loading and error states |
| Client state | Local state and context; a separate library only when really needed | |
| API client | Types and the client are generated from `docs/api/*.openapi.yaml` (**openapi-typescript + openapi-fetch**) | A mismatch with the contract is caught by the compiler |
| Styles | **Tailwind CSS**, a small set of our own components on semantic HTML | Low risk: it can be replaced without touching the rest |
| Sign-in | Through the Gateway as a BFF: the browser gets a cookie session, JS never sees tokens (ADR-0014); requests use `credentials: 'include'` and a CSRF header | |
| Tests | **Vitest + Testing Library**, **MSW** (API mocks by contract), **Playwright** (E2E) | |
| Quality | ESLint + Prettier, `strict` TypeScript, accessibility checks with `eslint-plugin-jsx-a11y` | |
| Structure | By feature: `features/catalog`, `features/basket`, `features/orders`, shared code in `shared/` | |
| Running and delivery | Dev: the Vite dev server with a proxy to the Gateway. Prod: the built static files in an **nginx** container | As in a typical Kubernetes deployment |

## Consequences

The stack is typical and well documented; a contract change immediately breaks the frontend build, which is what we want. Tailwind and the UI choices can be changed without affecting the architecture. SSR (Next.js) is deliberately not taken: it makes the system more complex and is not needed for the learning goals.
