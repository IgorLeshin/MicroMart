# 05. Cost Policy (Azure)

Status: Draft · Updated: 2026-09-21

**Goal:** not to get an unexpected bill. The free trial has ended, so any paid Azure resource is a risk until proven otherwise.

> All prices below are approximate and change. Before phase 7 and before creating each resource we check the current prices in the Azure Pricing Calculator and on the free services page. The numbers in this document are orders of magnitude, not quotes.

## Basic rules

1. **Local by default.** Everything that can be learned locally (Kubernetes, Kafka, Redis, PostgreSQL, OpenTelemetry) is learned locally.
2. **Nothing is created without confirmation.** Claude does not run `az ...` that creates resources and does not deploy to Azure without an explicit "yes" after the cost pre-flight.
3. **The session model.** We use Azure in short sessions: create from Bicep → work → delete the whole resource group.
4. **One resource group per session,** with the tags `project=micromart` and `expires=<date>`. Deleting the group is the only way to switch things off.
5. **A budget alert before the first resource:** Cost Management → Budgets, thresholds 50/80/100% by email. An alert does not stop spending, so it does not replace teardown.
6. **After each session** — a check in Cost Analysis and in the list of the subscription's resources: we make sure nothing extra is left.
7. **The actual costs** of each session are recorded in the roadmap (phase 7).

## Cost pre-flight (mandatory template)

Before any Azure action Claude fills in and shows:

```
Action: <what we are going to do>
Resources: <list with SKU and region>
Explicit costs: <for each resource: price/hour and the estimate for an N-hour session>
Hidden costs: <disks, IPs, traffic, logs, auto-start, retention...>
Free tier: <what is covered and which limits apply>
How to stop: <the exact teardown command>
Risk of an unexpected bill: low / medium / high and why
Free alternative proposed: <local / GHCR / ...>
```

## Catalog of explicit and hidden costs

| Resource | Explicit cost | Hidden costs and traps |
|----------|---------------|------------------------|
| **AKS** | The control plane on the Free tier is free; we pay for the nodes (VMs) | A stopped cluster (`az aks stop`) does not pay for VMs, but keeps paying for disks and public IPs. The Standard Load Balancer and its public IP are paid. Outbound traffic (egress) is paid after the free limit. Do not choose the Standard/Premium control plane tier. Node autoscaling can increase the bill |
| **VM nodes** | Hourly charge (B-series are cheap) | At least 1 node; the system pool and the workload share it. The OS disk is always paid |
| **Container Registry (ACR)** | Basic — a fixed monthly fee regardless of use | It pays even when empty. **Alternative: GHCR (GitHub Container Registry), free for public images**, or a local kind registry |
| **Log Analytics / Container Insights / Azure Monitor** | A charge per GB ingested; there is a free monthly volume | Container Insights on AKS easily generates a lot of logs; retention beyond the free period is paid. Off by default on AKS, switched on deliberately |
| **Application Insights** | A free monthly ingestion volume | Beyond the limit, a charge per GB. Sampling and a daily cap are mandatory |
| **Azure Database for PostgreSQL Flexible** | A charge for compute + storage | A stopped server **starts automatically after 7 days** and pays again. Backups and storage are paid. The 12-month free offer is only for new accounts. **Alternative: PostgreSQL in a pod** (uses node resources, but without a separate charge) |
| **Azure Cache for Redis** | No free tier, paid hourly | It pays while it exists. **Alternative: Redis in a pod** |
| **Broker:** Service Bus / Event Hubs | Service Bus Basic is very cheap; Standard has a fixed monthly fee; Event Hubs (Kafka endpoint) charges per throughput unit | Depends on the SKU and the hours. **Alternative: Kafka/RabbitMQ in a pod** |
| **Public IP, Load Balancer, NAT Gateway, Application Gateway** | Hourly charge | Public IPs pay even when not attached. NAT Gateway and App Gateway are expensive: do not use them |
| **Managed Disks / Storage** | A charge per GB per month | Disks stay after a cluster or VM is deleted if they were created outside the resource group (for example, the node resource group `MC_*` is deleted together with the cluster, but standalone disks and snapshots are not) |
| **Defender for Cloud** | Some plans are paid | Check that paid plans did not switch on automatically |
| **Key Vault** | Almost free (per operation) | Soft-delete keeps the name; not critical money-wise |
| **Azure DevOps** | Free for up to 5 users; 1 free hosted parallel job (up to 1800 min/month) for private projects | New organisations **do not get** free parallelism automatically: you need a request form (usually 4–5 business days) **or linking an Azure subscription with billing** to the organisation. The second way makes it possible to buy paid parallel jobs by accident: do not use it. The alternative is a self-hosted agent without a billing link. Do not use the paid Test Plans/Artifacts |
| **Traffic (egress)** | The first GBs are free, then paid | Pulling images or data from another region; exporting logs |

## Risk levels by phase

| Phase | Azure costs | Comment |
|-------|-------------|---------|
| 0–6 | Zero | Local work only. Azure DevOps/GitHub — free tiers |
| 7 | Paid, controlled | One AKS cluster on 1 node, sessions of a few hours, teardown |
| 8 | Zero | Mongo/Elasticsearch locally |

## Recommended setup for phase 7 (preliminary, to be refined by the pre-flight)

- AKS Free tier, no autoscaling. **The size and number of nodes are defined by the phase 5 measurements** (`docs/runbooks/resource-footprint.md`), not by a guess. Keycloak, Kafka, PostgreSQL, Redis and all the services together will almost certainly not fit on one small 4 GB node (this is an estimate, not a measurement). Options: one bigger node (more expensive per hour), a reduced set of components in Azure (for example, without Notification and Elasticsearch), or two nodes. AKS also reserves part of the node's resources for system components.
- Images in **GHCR**, not ACR.
- PostgreSQL, Redis and Kafka (or RabbitMQ) **inside the cluster** as pods, without managed services.
- Telemetry: OTLP → free options (Application Insights within the free ingestion with a daily cap; or the Grafana Cloud free tier). Container Insights is off.
- Public ingress: one Standard LB + one IP (unavoidable), or access through `kubectl port-forward` without a public IP.
- Teardown: `az group delete -n <rg> --yes` and a Cost Analysis check.

## Open questions (to close before phase 7)

**Budget: not set. This blocks phase 7 (NFR-CST-01).** Until there is a number here, no Azure actions are taken.

- Is there a Visual Studio / MSDN subscription (it gives a monthly credit with a **hard spending limit** — the most reliable protection)? A normal pay-as-you-go subscription has no hard limit.
- What monthly budget is acceptable (for example, ≤ $10)?
- What state is the subscription in after the trial ended (was it switched to pay-as-you-go automatically, which resources are left)?
