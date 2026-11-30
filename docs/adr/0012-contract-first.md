# ADR-0012: Contracts are written before code (contract-first)

- Status: Accepted (2026-09-21)
- Date: 2026-09-21
- Related: [06-api-and-event-conventions.md](../06-api-and-event-conventions.md), NFR-TST-01
- Translated to English: 2026-11-29 (ADR-0023)

## Context

The project is document-driven. Contracts (REST and events) are the boundaries between services, the most expensive part of the system to change.

## Options

1. **Contract-first:** OpenAPI and event schemas live in `docs/api/`, are written before code and are checked by contract tests.
2. **Code-first:** the contract is generated from code (Swashbuckle and the like). Faster, but the contract becomes a by-product of the code, and it cannot be reviewed before implementation.

## Decision

Contract-first. A contract change is made in `docs/api/`, reviewed, then implemented. CI checks that the service matches the contract.

## Consequences

A little more work at the start of a feature; in return, the boundaries are reviewed before code, contract tests are reproducible, and clients can be generated (for example, TypeScript for React).
