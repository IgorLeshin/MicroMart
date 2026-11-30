# MicroMart

A learning e-commerce system built from microservices. The project exists to learn a production-like architecture in practice: a database per service, a cache, a message broker, authentication, telemetry, Kubernetes, load balancing, a saga. Everything is added step by step, following the [roadmap](docs/02-roadmap.md).

Development is **document-driven**: first the document, then the code. The entry point to the documentation: [docs/README.md](docs/README.md). The repository is in English; a Russian reading copy of the documentation is generated locally in `docs/.ru/` ([ADR-0023](docs/adr/0023-english-repository-language.md)).

## Status

Phase 6 (saga) is done: Payment with a fake provider, Inventory reservations, the `Confirmed`/`Paid`/`Completed` statuses, cancellation by the customer and the saga deadline. The order saga was first built as choreography (the `saga-choreography` tag), then rewritten as orchestration inside Order ([ADR-0022](docs/adr/0022-saga-orchestration-approach.md)): commands through Kafka and the outbox, confirmed compensations, the saga state at `GET /api/v1/orders/{id}/saga` (admin). The written comparison of the approaches: [docs/07-order-saga.md](docs/07-order-saga.md#comparing-choreography-and-orchestration). The full E2E suite is green against the cluster (14/14), .NET has 760 tests in 29 projects. To run: `deploy/k8s/install-cluster-infra.sh` (once), then `deploy/k8s/deploy-local.sh`. The next step is phase 7 (Azure): first the budget and the cost pre-flight, see the [roadmap](docs/02-roadmap.md). Setting up a work machine: [docs/runbooks/dev-setup.md](docs/runbooks/dev-setup.md).
