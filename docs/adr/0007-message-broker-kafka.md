# ADR-0007: The message broker is Kafka

- Status: Accepted (2026-09-25)
- Date: 2026-09-21
- Related: NFR-ARC-03, NFR-ARC-04, ADR-0010
- Translated to English: 2026-11-29 (ADR-0023)

## Context

We need a broker for domain events, the outbox and later the saga. Goals: learning and minimal Azure costs.

## Options

| | Kafka | RabbitMQ | Azure Service Bus |
|---|-------|----------|-------------------|
| Model | Distributed log, partitions, consumer groups, replay | Queues and exchanges, push delivery | Queues and topics, a managed service |
| Learning value | High (partitions, ordering, offsets, replay, widely in demand) | Medium (classic messaging patterns) | Low, tied to Azure |
| Locally | Docker, KRaft mode, 1 broker | Docker, lightweight | Emulator only |
| Resources | Noticeable (memory) | Small | — |
| Azure costs | Own pod in AKS, needs node memory (may require a bigger node) | Own pod, cheaper in memory | Basic is very cheap, Standard has a monthly fee; session-based use is possible |

## Decision (proposal)

**Kafka** (KRaft, one broker): you named it from the start, it has the highest learning value, and it is the industry standard for event-driven systems. Access to the broker is isolated behind a port interface, so that replacing it does not affect the domain.

**Risks and trade-off:** Kafka is heavier than RabbitMQ; phase 7 may need a bigger node. If the cost turns out to be unacceptable, the broker may be replaced for the Azure session (a separate ADR).

## Consequences

We will have to work deliberately with partition keys, ordering, idempotency and at-least-once delivery. The choice of client library is the open question Q6.

**Clarification (2026-09-25, Azure cost before acceptance):** under the phase 7 plan (`05-cost-policy.md`) both Kafka (KRaft, one broker) and RabbitMQ run as a pod inside AKS, not as a managed service — so there is no separate line-item charge for the broker, only node memory. The real difference is that the Kafka Java process reserves noticeably more memory than the RabbitMQ Erlang process, and this may push the node size to the next class during a short phase 7 session that is torn down afterwards; that is a difference of a few dollars per session, not a recurring bill. Managed options (Service Bus Standard, Event Hubs) are deliberately not considered — they have a fixed monthly fee that keeps running between sessions and does not fit the "create from Bicep → delete the whole resource group" model of `05-cost-policy.md`. Result: the price difference between Kafka and RabbitMQ in Azure is small and secondary to the actual measurement of the whole stack in phase 5; the decision is made on the original arguments (learning value, industry standard), not on cost.
