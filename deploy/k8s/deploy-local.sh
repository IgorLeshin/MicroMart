#!/usr/bin/env bash
# Brings the whole MicroMart stack up on Docker Desktop Kubernetes (docs/04
# "Kubernetes (phase 5)"). Builds every image, pushes it to a local throwaway
# registry, applies overlays/local, then waits for the migrate/seed Jobs and
# Deployments to become ready, so a caller sees one clear go/no-go instead of
# the transient not-ready state every pod goes through while its Job
# dependency is still running.
#
# Local registry, not imagePullPolicy: Never on the shared Docker daemon
# (tried first, documented in the PR-0067 convention, proven wrong live):
# this Docker Desktop installation uses the containerd image-store backend
# (`docker info` -> Storage Driver: overlayfs, driver-type:
# io.containerd.snapshotter.v1), where images built via plain `docker build`
# land in containerd's "moby" namespace but kubelet's CRI looks in "k8s.io" -
# they don't automatically share, so Never reported ErrImageNeverPull even
# though `docker images` showed the tag. A registry sidesteps the namespace
# split entirely and is the same shape phase 7 will need for ACR.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$repo_root"

context=$(kubectl config current-context)
if [ "$context" != "docker-desktop" ]; then
  echo "Refusing to continue: current kubectl context is '$context', not 'docker-desktop'." >&2
  echo "Run 'kubectl config use-context docker-desktop' first, or fix the context - this script applies namespace-wide resources." >&2
  exit 1
fi

# overlays/local contains a Gateway (ADR-0021) - without the controller and
# its GatewayClass, apply would fail on the missing CRD (or leave the Gateway
# silently unprogrammed), so fail here with the actual fix instead.
if ! kubectl get gatewayclass envoy >/dev/null 2>&1; then
  echo "GatewayClass 'envoy' not found - run deploy/k8s/install-cluster-infra.sh once first." >&2
  exit 1
fi

# Loopback only: the registry has no auth/TLS and every Deployment pulls with
# imagePullPolicy: Always, so a registry published on 0.0.0.0 would let anyone
# on the LAN push a replacement image that the next rollout runs (found by
# security-reviewer at phase 5 closure). Docker Desktop's kubelet still reaches
# it as localhost:5000 (verified live). A registry left over from an older run
# with a non-loopback binding is recreated - images are re-pushed right below.
registry_host_ip=$(docker inspect micromart-registry \
  --format '{{(index (index .HostConfig.PortBindings "5000/tcp") 0).HostIp}}' 2>/dev/null || true)
if docker inspect micromart-registry >/dev/null 2>&1 && [ "$registry_host_ip" != "127.0.0.1" ]; then
  echo "==> Recreating local registry bound to loopback (was '${registry_host_ip:-0.0.0.0}')"
  docker rm -f micromart-registry >/dev/null
fi
if ! docker inspect micromart-registry >/dev/null 2>&1; then
  echo "==> Starting local registry (127.0.0.1:5000)"
  docker run -d --name micromart-registry --restart always -p 127.0.0.1:5000:5000 registry:2.8.3
fi

echo "==> Building and pushing images (tag :local)"
build_and_push() {
  local dockerfile="$1" name="$2"
  docker build -f "$dockerfile" -t "localhost:5000/micromart/$name:local" .
  docker push "localhost:5000/micromart/$name:local"
}
build_and_push src/Catalog/Catalog.Api/Dockerfile      catalog-api
build_and_push src/Basket/Basket.Api/Dockerfile        basket-api
build_and_push src/Order/Order.Api/Dockerfile          order-api
build_and_push src/Inventory/Inventory.Api/Dockerfile  inventory-api
build_and_push src/Payment/Payment.Api/Dockerfile      payment-api
build_and_push src/Gateway/Dockerfile                  gateway
build_and_push web/Dockerfile                          web

# Jobs are immutable after creation (unlike Deployments) - a re-run with a
# freshly rebuilt :local image would otherwise fail to apply. Jobs are
# one-off by design, so deleting and recreating on every run is correct, not
# a workaround.
echo "==> Deleting any previous migrate/seed Jobs (Job specs are immutable)"
kubectl delete job -n micromart --ignore-not-found \
  catalog-init basket-migrate order-migrate inventory-migrate payment-migrate kafka-topics

echo "==> Applying deploy/k8s/overlays/local"
kubectl apply -k deploy/k8s/overlays/local

# docs/04 "Kafka topics" (PR-0103): the consumers must subscribe after their
# topics exist, otherwise a topic created later reaches them only on the next
# metadata refresh (5 minutes). A consumer pod is ready without its topics,
# so readiness cannot order this - wait here, before the restart below
# recreates the consumer pods.
echo "==> Waiting for the Kafka topics Job"
kubectl wait --for=condition=complete --timeout=300s -n micromart job/kafka-topics

# The tag never changes (:local), so `kubectl apply` sees an unchanged pod
# template and keeps the old pods running the old image - a rebuild alone
# deploys nothing (found in phase 6, PR-0081: the E2E passed against
# pre-change code). Restarting recreates the pods, and imagePullPolicy:
# Always pulls the image just pushed. Digest pinning (phase 7 prerequisite,
# docs/02-roadmap.md) makes this unnecessary.
echo "==> Restarting Deployments built from :local images"
kubectl rollout restart -n micromart \
  deployment/catalog-api deployment/basket-api deployment/order-api \
  deployment/inventory-api deployment/payment-api deployment/gateway deployment/web

echo "==> Waiting for migrate/seed Jobs to complete"
kubectl wait --for=condition=complete --timeout=300s -n micromart \
  job/catalog-init job/basket-migrate job/order-migrate job/inventory-migrate job/payment-migrate

echo "==> Waiting for Deployments to become ready"
for d in postgres-catalog postgres-basket postgres-order postgres-inventory postgres-payment postgres-keycloak \
         redis kafka keycloak aspire-dashboard \
         catalog-api basket-api order-api inventory-api payment-api gateway web; do
  kubectl rollout status -n micromart "deployment/$d" --timeout=180s
done

echo "==> Waiting for the entry point (Envoy Gateway)"
kubectl wait --for=condition=Programmed --timeout=120s -n micromart gateway/micromart

echo "==> Done. Add to your hosts file (as admin), then open http://micromart.local :"
echo "    127.0.0.1 micromart.local keycloak.micromart.local"
