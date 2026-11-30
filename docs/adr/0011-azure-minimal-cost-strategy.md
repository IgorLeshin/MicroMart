# ADR-0011: Local by default, Azure in short sessions with teardown

- Status: Accepted
- Date: 2026-09-21
- Related: NFR-CST-01, [05-cost-policy.md](../05-cost-policy.md)
- Translated to English: 2026-11-29 (ADR-0023)

## Context

The trial has ended, and there was an unexpected bill before. The goal is to see the system in Azure and work with OpenTelemetry, but without ongoing costs.

## Decision

- Phases 0–6 and 8 are local only.
- Phase 7 is Azure in short sessions: Bicep → work → delete the resource group.
- Managed PaaS services with ongoing charges (ACR, Azure Cache for Redis, PostgreSQL Flexible, Log Analytics with Container Insights) are not used by default.
- Before every action in Azure: a cost pre-flight and explicit confirmation by the owner.
- A budget alert and a Cost Analysis check after every session.

## Consequences

Some managed Azure services will stay unexplored, but this loss is a deliberate choice. If a hard spending limit becomes available (Visual Studio subscription), the strategy is reviewed in a new ADR.
