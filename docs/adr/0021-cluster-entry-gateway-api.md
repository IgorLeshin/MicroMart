# ADR-0021: The cluster entry point — Gateway API + Envoy Gateway

- Status: Accepted (2026-09-30)
- Date: 2026-09-30
- Related: NFR-ARC-02, NFR-SEC-03, NFR-PERF-01, ADR-0004, ADR-0014, ADR-0020, phases 5 and 7
- Translated to English: 2026-11-29 (ADR-0023)

## Context

The phase 5 roadmap requires "an ingress controller as the load balancer" in front of the system; the PR-0067 convention (`docs/04`, section "Kubernetes (phase 5)") named specifically **ingress-nginx** + the `Ingress` resource. Before installing it we found out that the Kubernetes project has officially retired ingress-nginx: best-effort support ended in March 2026, there are no more releases or vulnerability fixes (an announcement by SIG Network and the Security Response Committee on 2025-11-11). The installation artifacts are available and work, but building on them what phase 7 will move to AKS means planning a migration in advance.

At the same time the `Ingress` resource itself is frozen (not deprecated, but not developed); its official successor is the **Gateway API** (`GatewayClass` / `Gateway` / `HTTPRoute`), GA and supported by most controllers.

Requirements for the entry point in this project: two hosts (`micromart.local` → `web`, `keycloak.micromart.local` → `keycloak` for the login redirect, see the PR-0069 lesson), `gateway` is not exposed outside (NFR-ARC-02), installation without Helm (ADR-0020 — do not introduce a second tool), free and local.

## Options

1. **ingress-nginx + `Ingress`** — exactly the original convention, the least new. Minus: an EOL component without security fixes, to be replaced in phase 7 anyway.
2. **Traefik + `Ingress`** — a supported controller, the old API. Minus: we learn an API the ecosystem is moving away from; the standard installation is Helm.
3. **Gateway API + Envoy Gateway** — the successor of Ingress, a role model (the infrastructure class / the gateway instance / the application routes are separated), installed with one pinned `install.yaml` through `kubectl apply --server-side`. Minus: more new concepts (three resource types instead of one), the Gateway API CRDs are installed into the cluster.

## Decision

**Gateway API + Envoy Gateway** (the project owner's choice, 2026-09-30). The deciding factors: a supported component instead of an EOL one; learning value — we learn the current API, not a frozen one; the role separation of the Gateway API maps exactly onto our separation "cluster infrastructure / overlays"; installation without Helm agrees with ADR-0020.

Layout:

- **Cluster infrastructure** (not part of the Kustomize application, installed by the script `deploy/k8s/install-cluster-infra.sh`): Envoy Gateway of a pinned version (`v1.8.3`, not `latest` — that one is built from main) + `GatewayClass envoy`.
- **`overlays/local`**: a `Gateway` (an HTTP listener on :80) and two `HTTPRoute`s — the hosts depend on the environment, so they live in the overlay, not in the base.

## Consequences

- The proxy chain gets one hop longer (browser → Envoy → nginx `web` → Gateway (YARP)): the Gateway must take both `X-Forwarded-For` hops into account, otherwise rate limiting (NFR-SEC-03) collapses into one bucket for the Envoy IP — this is checked live and fixed in the rollout step.
- `Gateway__TrustedProxyHops` must equal the number of our proxies in front of the Gateway (YARP); any change of the chain (a `ClientTrafficPolicy` with `xForwardedFor`, a cloud LB/CDN in phase 7) requires recalculating the value: more than the real number — an entry written by the client in the header is taken as the client address (spoofing); fewer — all visitors end up in one bucket.
- A known limitation (security-reviewer, PR-0072): a pod **inside** the cluster can call `web`/`gateway` directly, bypassing Envoy, with a forged `X-Forwarded-For` and pick its own rate limit bucket — this existed before this step too (with one hop). Rate limiting against in-cluster clients is best-effort; it is closed by a `NetworkPolicy` (`gateway` ← only `web`, `web` ← only the Envoy pods), provided the CNI enforces them — a separate decision, not in this step.
- The `HTTPRoute` for Keycloak is limited to the paths `/realms/micromart` and `/resources`: the admin console and the `master` realm cannot be reached from outside (Docker Desktop publishes port 80 on all interfaces, that is, on the LAN too).
- Phase 7: AKS needs a controller that implements the Gateway API; Envoy Gateway moves as is, and the decision on a managed alternative is made in phase 7 after the cost pre-flight. The cost in this phase is zero (local).
- Envoy Gateway creates a `Service` of type `LoadBalancer`; on Docker Desktop it is published on `localhost`, in AKS it will be a paid Standard LB + a public IP (see `docs/05-cost-policy.md`).
- A homonym: the `Gateway` resource (Gateway API) and the Gateway (YARP, ADR-0004) are different things; in the documents the Kubernetes resource is written in monospace, the service as "Gateway (YARP)".
