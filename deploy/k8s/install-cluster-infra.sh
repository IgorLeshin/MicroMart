#!/usr/bin/env bash
# One-time (per cluster) infrastructure MicroMart's manifests depend on but do
# not own (docs/04 "Kubernetes (phase 5)", ADR-0021): Envoy Gateway as the
# Gateway API implementation, the GatewayClass overlays/<env> Gateways refer
# to, and metrics-server (Metrics API for HPA and `kubectl top`). Idempotent -
# safe to re-run; deploy-local.sh does not call it, so a normal redeploy never
# touches cluster-wide resources.
set -euo pipefail

# Pinned, not "latest": Envoy Gateway's "latest" artifact is built from main.
envoy_gateway_version="v1.8.3"

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$repo_root"

context=$(kubectl config current-context)
if [ "$context" != "docker-desktop" ]; then
  echo "Refusing to continue: current kubectl context is '$context', not 'docker-desktop'." >&2
  exit 1
fi

echo "==> Installing Envoy Gateway $envoy_gateway_version (Gateway API CRDs included)"
# --server-side: the bundled CRDs exceed the client-side apply annotation
# size limit (last-applied-configuration), per Envoy Gateway's install docs.
kubectl apply --server-side \
  -f "https://github.com/envoyproxy/gateway/releases/download/$envoy_gateway_version/install.yaml"

echo "==> Waiting for the Envoy Gateway controller"
kubectl wait --for=condition=Available --timeout=300s -n envoy-gateway-system deployment/envoy-gateway

echo "==> Applying deploy/k8s/cluster (GatewayClass)"
kubectl apply -f deploy/k8s/cluster/gatewayclass.yaml
kubectl wait --for=condition=Accepted --timeout=60s gatewayclass/envoy

echo "==> Installing metrics-server (HPA, kubectl top)"
kubectl apply -k deploy/k8s/cluster/metrics-server
kubectl wait --for=condition=Available --timeout=180s -n kube-system deployment/metrics-server

echo "==> Done."
