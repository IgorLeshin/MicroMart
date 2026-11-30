# ADR-0006: PostgreSQL by default (a database per service) and Redis as a cache

- Status: Accepted
- Date: 2026-09-21 (clarified: the role of Redis)
- Related: NFR-ARC-01, FR-BSK-01, FR-BSK-02
- Translated to English: 2026-11-29 (ADR-0023)

## Context

We need a realistic data ownership model and a second type of storage. Azure costs must be minimal.

## Decision

- PostgreSQL is the default relational store. **Each service has its own logical database** (locally one PostgreSQL instance with separate databases and users is allowed; in Kubernetes, as needed).
- Redis is a **read cache** (cache-aside) and a store for short-lived temporary data. The basket is stored in PostgreSQL as the source of truth, because it must live for a long time and be available from different devices (FR-BSK-01/02); Redis speeds up reading it and can be lost without losing data. The original plan "basket only in Redis" is rejected: it does not fit long-term storage.
- Data access: EF Core with migrations.
- MongoDB and Elasticsearch are considered in phase 8 in a separate ADR.
- **Azure:** we do not use managed PostgreSQL and Redis (expensive, with hidden costs, see [05-cost-policy.md](../05-cost-policy.md)); in phase 7 we run them as pods in AKS.

## Consequences

No joins between services; consistency through events. Running databases in pods means that backups and fault tolerance are not production-grade; for a learning goal this is acceptable.

**Clarification (2026-11-23, availability when Redis fails):** "can be lost without losing data" guaranteed only that the data is safe, not that the service keeps working. A test with the Redis container stopped showed that the basket did not work at all: every cache call threw `RedisConnectionException` after 5 s. Now the requirement is explicit (NFR-REL-03): a cache error is a miss, and the Redis client is set up to fail fast (`BacklogPolicy.FailFast`, `AbortOnConnectFail=false`, 1 s timeouts). The price: a cache write that failed during the outage leaves the old basket snapshot in Redis until the TTL expires. This affects only how the basket is shown, not how it is changed.
