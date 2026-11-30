# Component resources (phase 5)

The actual requests/limits and consumption of each MicroMart component in the local cluster — an output of phase 5 ([roadmap](../02-roadmap.md#phase-5-kubernetes-locally)) and an input for choosing the node size in phase 7. The rules by which the values are set: [04-engineering-handbook.md](../04-engineering-handbook.md) → "Resources (requests/limits)", "HPA". The values in the manifests: [`deploy/k8s/overlays/local/resources.yaml`](../../deploy/k8s/overlays/local/resources.yaml).

## How it was measured

- **Environment:** Docker Desktop Kubernetes 1.36.1, one node (22 vCPU, 32 GiB), 2026-09-30. All values are from `kubectl top pod` (metrics-server, a window of ~15–30 s).
- **Idle:** 3 min after the load ended, no traffic.
- **Under load:** a snapshot at 2/3 of a run of `deploy/k8s/k6/run-load-test.sh` — 100 RPS on `GET /api/v1/products` through Envoy → `web` → `gateway` → `catalog-api` → `postgres-catalog` (NFR-PERF-01; the run's result: p95 4.6 ms, 0 errors). The scenario loads only the catalog path — for the other components "under load" is the same as idle.
- **With the limits already set:** a memory limit changes the runtime's behaviour (the GC heap ceiling in .NET, the Keycloak JVM heap as a % of the limit); a measurement without limits overstated memory up to 2 times (PR-0073).

## By component

CPU in millicores (m), memory in MiB. No component has a CPU limit (deliberately, see docs/04).

| Component | Replicas | CPU request | Mem request | Mem limit | Idle CPU / Mem | 100 RPS CPU / Mem | Note |
|---|---|---|---|---|---|---|---|
| `catalog-api` | 1–3 (HPA) | 200 | 128 | 384 | 2–5 / 77–97 per pod | 48–148 per pod, 277 in total / 56–96 | 3 replicas under load, see "HPA" below |
| `basket-api` | 1–3 (HPA) | 100 | 128 | 384 | 2 / 93 | — | not loaded |
| `order-api` | 1 | 100 | 128 | 384 | 3 / 109 | — | no HPA (outbox relay) |
| `inventory-api` | 1 | 100 | 128 | 384 | 3 / 92 | — | not loaded; no HPA since phase 6 (outbox relay, PR-0081) |
| `payment-api` | 1 | 100 | 128 | 384 | 10 / 103 | — | phase 6: measured idle after rollout, no HPA (outbox relay) |
| `gateway` | 1 | 150 | 96 | 384 | 9 / 68 | 132 / 69 | no HPA (BFF sessions in memory) |
| `web` (nginx) | 1 | 50 | 32 | 128 | 1 / 16 | 33 / 16 | |
| `postgres-catalog` | 1 | 100 | 96 | 384 | 5 / 29 | 62 / 70 | the list is not cached — every request goes to the database |
| `postgres-basket` / `-order` / `-inventory` / `-payment` / `-keycloak` | 1 each | 50 | 64 | 384 | 4–5 / 25–26 | — | |
| `kafka` | 1 | 50 | 512 | 1024 | 27 / 415 | 14 / 391 | JVM `-Xmx512M`; was ~255m before the probes fix |
| `keycloak` | 1 | 100 | 640 | 1536 | 2 / 599 | — | JVM heap 70% of the limit; a cold start takes seconds of CPU |
| `redis` | 1 | 25 | 32 | 128 | 4 / 5 | — | |
| `aspire-dashboard` | 1 | 50 | 256 | 512 | 6 / 207 | 39 / 209 | receives the telemetry of all services — grows with traffic |

## Total for the `micromart` namespace

| | 1 replica everywhere | HPA at maximum (catalog/basket/inventory ×3) |
|---|---|---|
| CPU requests | 1225m | 2025m |
| Memory requests | 2432 MiB | 3200 MiB |
| Memory limits | 7168 MiB | 9472 MiB |
| Actual, idle | ~80m / ~1.8 GiB | — |
| Actual, 100 RPS | ~590m / ~2.0 GiB (with 3 `catalog-api` replicas) | — |

## Cluster infrastructure (outside the application)

Installed by `deploy/k8s/install-cluster-infra.sh`; the requests are the defaults from the upstream manifests and were not calibrated.

| Component | CPU request | Mem request | Mem limit | Idle CPU / Mem |
|---|---|---|---|---|
| Envoy Gateway (controller) | 100 | 256 | 1024 | 2 / 36 |
| Envoy proxy (`envoy` + `shutdown-manager`) | 100 + 10 | 512 + 32 | — | 11 / 46 |
| metrics-server | 100 | 200 | — | 3 / 26 |

Envoy proxy requests 544 MiB while actually using 46 — in phase 7 we should set our own values through the `EnvoyProxy` resource, otherwise they go into the node size calculation as is.

## HPA and load balancing

- **Calibrating the `catalog-api` CPU request 100m → 200m:** at 100m the NFR load hit the maximum at once (3 replicas, 71–116% of the request). At 200m: 1 → 2 → 3 replicas with 37–40% utilisation on three — by the HPA formula (⌈3 × 0.38 / 0.7⌉ = 2), under continued load it would go back to 2 after the scale-down stabilisation window (5 min; a 3-minute run does not show this — a conclusion, not a measurement). The step to 3 is a transient scale-up effect: a new pod warms up its JIT, and the metrics lag by 15–30 s.
- **Balancing by connections:** the Gateway (YARP) recreates its connections to the APIs every 30 s (`Gateway:UpstreamConnectionLifetimeSeconds`, PR-0076) — without this the new replicas got no traffic at all. At 100 RPS the traffic at any given moment still goes mostly to one pod and jumps between pods (see the 48–148m spread in the table) — the distribution is even only on average over time. Per-request balancing is in the roadmap backlog.

## What this means for phase 7

- The sum of the application's requests is ~1.2 vCPU and ~2.4 GiB, with HPA at maximum ~2 vCPU and ~3.2 GiB; plus the cluster infrastructure (~0.3 vCPU and ~1 GiB of requests by the upstream defaults) and the AKS system pods. The actual consumption is noticeably lower than the requests — requests reserve room for scheduling, they are not a load forecast.
- The largest memory consumers are the JVMs (Keycloak ~600 MiB, Kafka ~400 MiB) and Aspire Dashboard (~200 MiB); in phase 7 some of them may be replaced by managed services — separate decisions with a cost pre-flight according to [05-cost-policy.md](../05-cost-policy.md).
- The values were measured on one local node where k6, Envoy and the system share the CPU — this is a measurement of this environment, not a forecast for AKS; in phase 7 the `run-load-test.sh` run is repeated there.
