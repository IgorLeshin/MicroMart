# 00. Vision

Status: Draft · Updated: 2026-09-21

## Problem and goal

We need a realistic training ground where microservice architecture can be learned by hand, not from slides: splitting along boundaries, asynchronous communication, data consistency, security, observability, operating in Kubernetes.

**Product:** the online shop MicroMart (catalog, basket, orders, payment, warehouse, notifications).
**Real goal:** learning. The product is a means, so simple business logic is a deliberate choice.

## Learning goals (by priority)

1. Designing services and boundaries (DDD-lite, database-per-service).
2. Synchronous and asynchronous communication (REST, Kafka events, outbox, idempotency).
3. Authentication and authorisation (OIDC/OAuth2, Keycloak, JWT).
4. Observability (logs, metrics, traces — OpenTelemetry).
5. Containers and orchestration (Docker, Kubernetes, ingress/load balancing).
6. Distributed transactions (saga: choreography → orchestration).
7. Infrastructure as code and the cloud (Bicep, Azure) — at minimal cost.
8. Polyglot storage (Redis, later MongoDB and Elasticsearch).

## Principles

- **Document-driven:** the document comes before the code.
- **Step by step:** each phase adds one or two new technologies, not everything at once.
- **Close to production, but without fanaticism:** decisions are justified in ADRs, not "because it is trendy".
- **Saving money:** local by default, Azure in short managed sessions ([05-cost-policy.md](05-cost-policy.md)).
- **Explainability:** Claude writes the code, and every non-obvious decision is explained to the project owner.

## Out of scope (for now)

Real payments and delivery (stubs only), multi-tenancy, mobile clients, recommendation systems, multi-region, PCI DSS compliance.

## Project success criteria

- The end-to-end scenario works: sign-up → browsing the catalog → basket → order → payment (stub) → notification.
- The system starts locally with one command and deploys to Kubernetes.
- The project owner can explain every decision made and its alternatives.
- The total Azure spending has not exceeded the budget agreed in advance.
