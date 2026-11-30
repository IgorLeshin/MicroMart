# ADR-0008: Bicep for Azure infrastructure

- Status: Accepted
- Date: 2026-09-21
- Translated to English: 2026-11-29 (ADR-0023)

## Context

Infrastructure must be created and deleted reproducibly, especially because of the requirement of zero leftover costs.

## Decision

Bicep (the native Azure language). One template per "session": the resource group is created and deleted as a whole. No resources are created by hand in the portal.

## Consequences

Lock-in to Azure (deliberate, the goal is to learn Azure). Bicep files are written and applied only after the cost pre-flight ([05-cost-policy.md](../05-cost-policy.md)). Checking templates locally (`az bicep build`, `what-if`) is free and is done before deployment.
