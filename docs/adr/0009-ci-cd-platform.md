# ADR-0009: CI/CD platform

- Status: Accepted (2026-09-21)
- Date: 2026-09-21
- Related: ADR-0002, [05-cost-policy.md](../05-cost-policy.md)
- Translated to English: 2026-11-29 (ADR-0023)

## Context

We need CI for the monorepo. Requirement: free. The project owner preferred Azure DevOps if it is free.

## Options

1. Azure DevOps: free for 5 users, unlimited private repositories. For hosted agents, free parallelism in new organisations may require a request; the alternative is a self-hosted agent (free, but on your machine).
2. GitHub + Actions: free minutes for private repositories (a monthly limit), unlimited for public ones; integrated with GHCR (a free image registry) and with the open-source ecosystem.

## Verified facts (September 2026)

- Azure DevOps: a new organisation **does not get free hosted parallelism automatically**. There are two ways: a request form (4–5 business days) or linking a paid Azure subscription to the organisation; the second creates a cost risk we avoid. Source: [Microsoft Learn, parallel jobs](https://learn.microsoft.com/en-us/azure/devops/pipelines/licensing/concurrent-jobs?view=azure-devops).
- GitHub Actions: free minutes for private repositories (a monthly limit, check the current plan), unlimited for public ones.

## Decision

**GitHub Actions + GHCR.** Reasons: no requests and no billing link, zero cost risk, GHCR is free instead of the paid ACR. Azure DevOps remains an option if you want to learn its pipelines specifically; then we use a self-hosted agent without a billing link.

The decision is made before phase 1 starts (we need a remote and the first workflow).

## Consequences

The pipeline must run by paths (monorepo). For the image registry we prefer GHCR over the paid ACR in any case.

**Question to the owner:** is there a wish to learn Azure DevOps Pipelines specifically, as a skill?
