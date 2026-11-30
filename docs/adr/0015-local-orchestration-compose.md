# ADR-0015: Local orchestration — Docker Compose (Aspire Dashboard as the telemetry viewer)

- Status: Accepted (2026-09-21)
- Date: 2026-09-21
- Related: NFR-OPS-01, phases 1, 4, 5
- Translated to English: 2026-11-29 (ADR-0023)

## Context

We need a way to run the whole system locally with one command. For .NET there is .NET Aspire (an AppHost in C#, a dashboard, built-in telemetry).

## Options

1. **Docker Compose:** universal, close to Kubernetes manifests (images, environment variables, networks, volumes), not tied to .NET.
2. **.NET Aspire AppHost:** an excellent developer experience (F5, dashboard, service discovery), but it hides infrastructure details and is tied to .NET; Kubernetes needs a separate manifest step.

## Decision

**Docker Compose** as the main way to run the system. The learning goal is containers and orchestration, and Compose shows them without an abstraction layer. In phase 4 we use **Aspire Dashboard as a separate container** (it accepts OTLP, is free and needs nothing from an AppHost). The Aspire AppHost may be considered later as an optional extra.

## Consequences

An F5 start of several services is set up through compound IDE launch configurations and Compose `watch` or profiles; slightly less convenient, but it honestly reflects the future environment. No Azure costs.
