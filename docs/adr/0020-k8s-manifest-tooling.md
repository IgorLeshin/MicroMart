# ADR-0020: Tooling for Kubernetes manifests — Kustomize

- Status: Accepted (2026-09-29)
- Date: 2026-09-29
- Related: NFR-PERF-01, phases 5 and 7, roadmap ("Decisions to make before a phase starts", row 5)
- Translated to English: 2026-11-29 (ADR-0023)

## Context

Phase 5 moves the system (5 applications + the Gateway, one Postgres per service, Redis, Kafka, Keycloak, Aspire Dashboard) into a local Kubernetes cluster (kind/Docker Desktop) and needs manifests: Deployment/Service/ConfigMap/Secret/probes/HPA. The roadmap separately requires choosing the templating tool in an ADR before phase 5 starts, and phase 7 (Azure/AKS) reuses the same manifests for a second environment.

The number of target environments for the whole roadmap is exactly two: the local cluster (phase 5) and AKS (phase 7); no multi-tenancy, no many environments per team, no reuse across projects is expected.

## Options

1. **Kustomize:** plain YAML (Deployment/Service/...) in `base/`, the differences between environments are `overlays/<env>` with strategic-merge/JSON patches on top of the base. No templating language, `kubectl apply -k` works out of the box (built into kubectl), the diff between environments reads as plain YAML.
2. **Helm:** the industry standard, a `values.yaml` per environment, `{{ }}` templating, install/upgrade/rollback as a separate model on top of `kubectl apply`, the chart as a reusable unit (chart repositories, chart versioning separate from the application).

## Decision

**Kustomize.** The deciding factors: (1) CLAUDE.md — "do not introduce abstractions beyond what the task requires": Helm templating and the release model (repo/version/values) is an abstraction that pays off with many environments or with charts reused across projects; here there are exactly two environments for the whole roadmap, and they do not differ in composition so much that direct patch files would be a problem. (2) The rule "one or two new technologies per phase" — phase 5 already introduces kind/Docker Desktop, an ingress controller, probes, HPA; Kustomize adds only a directory layout (`base`/`overlays`), not a second templating language on top of Kubernetes YAML, which is itself new in this roadmap. (3) `kubectl` supports `-k` without installing an extra tool — fewer moving parts in CI and on the local machine.

Helm is not rejected forever: if in phase 7 or later we need parameterisation that Kustomize makes awkward (for example, many small flags that differ per service), we can migrate selectively — the base YAML from the Kustomize `base/` moves into Helm templates almost without changing the set of resources, only with `{{ }}` added.

## Consequences

The configuration differences between the `local` and `azure` overlays (images/tags, resources, secrets, replicas) are expressed as patch files, not as one `values.yaml` — as the number of varying parameters grows in phase 7 this may become more verbose than an equivalent Helm chart; a trade-off accepted explicitly for simplicity now. Formally it removes the only phase 5 blocker from the roadmap table "Decisions to make before a phase starts".
