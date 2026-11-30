# ADR-0002: Monorepo

- Status: Accepted
- Date: 2026-09-21
- Translated to English: 2026-11-29 (ADR-0023)

## Context

One developer, a learning project, many cross-service changes (contracts, documentation, infrastructure).

## Options

1. Monorepo: atomic changes to code and documents, one CI, an easy overview.
2. One repository per service: closer to "independent teams", but the synchronisation overhead is high for one person.

## Decision

Monorepo. Services are independent at the level of code and deployment (separate projects, images, path-based pipelines); shared code is kept to a minimum.

## Consequences

CI must run by changed paths so that it does not build everything every time. Service isolation is kept by discipline (no references between service projects) and checked by architecture tests.
