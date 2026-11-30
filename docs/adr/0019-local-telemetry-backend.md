# ADR-0019: Local telemetry backend — Aspire Dashboard in Docker Compose

- Status: Accepted (2026-09-28)
- Date: 2026-09-28
- Related: ADR-0015, NFR-OBS-01/02, phase 4
- Translated to English: 2026-11-29 (ADR-0023)

## Context

Phase 4 adds OpenTelemetry (traces, metrics, logs) and needs a local backend that accepts OTLP and lets us see a trace through the Gateway and Kafka all the way to the consumer (NFR-OBS-02). By the roadmap rule ("a phase does not start while its decisions are in the Proposed status") this is the last item blocking the start of phase 4 — the direction is already outlined in ADR-0015 ("in phase 4 we use Aspire Dashboard as a separate container"), but the roadmap separately requires exactly this ADR before the phase starts.

> Clarification (2026-09-29, phase 4 close): "one trace from the browser" in the original text above is a simplification of the motivation, not a literal criterion. The Kafka part of the trace (`<topic> publish`→`<topic> process`) starts anew at the outbox relay (a separate background timer, not in the context of the original HTTP request), rather than continuing the browser request — see [02-roadmap.md](../02-roadmap.md#phase-4-observability-and-resilience) and PR-0062. This does not affect the decision itself (Aspire Dashboard as a container) — it did not depend on the exact semantics of trace continuity.

## Options

1. **Aspire Dashboard as a container in the existing Docker Compose** (a continuation of ADR-0015): one container, accepts OTLP (grpc/http) without any setup, free, one UI for traces/metrics/logs at once, needs nothing from the .NET Aspire AppHost.
2. **Jaeger + Prometheus + Grafana separately**: a mature stack widely used in the industry, but traces/metrics/logs are three different tools and three configurations for a five-day phase.
3. **The LGTM stack (Grafana + Tempo + Loki + Prometheus)**: production-grade observability in one UI, but noticeably more containers and memory than is justified for a local learning phase (phase 5 separately measures the actual footprint before Azure).
4. **.NET Aspire AppHost**: already rejected in ADR-0015 as the main way of orchestration (tied to .NET, hides infrastructure, a separate path for Kubernetes).

## Decision

**Aspire Dashboard as a separate container in `deploy/compose/docker-compose.yml`**, without an AppHost — the services send OTLP directly to the container over OTLP/gRPC. One tool for traces, metrics and logs at once, zero configuration, no Azure costs — a continuation of the already accepted ADR-0015, not a new direction.

## Consequences

Aspire Dashboard is a dev/debug tool: it does not keep data for long, has no alerting, and does not fit as the backend for phase 7 (Azure picks a cloud backend separately; that is already a separate roadmap item for phase 7). Formally it removes the only phase 4 blocker from the roadmap table "Decisions to make before a phase starts".
