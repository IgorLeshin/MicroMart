# ADR-0001: Record architecture decisions in ADRs

- Status: Accepted
- Date: 2026-09-21
- Translated to English: 2026-11-29 (ADR-0023)

## Context

The project is a learning project and document-driven: it matters to remember not only what we decided, but also why, and which alternatives we rejected.

## Decision

Every significant decision is written as a separate file `docs/adr/NNNN-slug.md` using the template `0000-template.md`. Accepted ADRs are not rewritten: a decision is changed by a new ADR with the status `Supersedes`.

## Consequences

A small documentation overhead; in return, a clear history of decisions and material for learning.
