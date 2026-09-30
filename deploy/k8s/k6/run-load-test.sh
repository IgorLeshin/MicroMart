#!/usr/bin/env bash
# NFR-PERF-01 load test (docs/04 "Нагрузочный тест (k6)"): TOTAL_RPS on the
# catalog list from PODS in-cluster k6 pods through Envoy, exact p95 over the
# merged raw samples, HPA catalog-api watched during the run.
# Usage: deploy/k8s/k6/run-load-test.sh [duration-seconds]   (default 180)
# Exit code: 0 - NFR-PERF-01 met at the target rate, 1 - not met or run failed.
# One run at a time: a leftover namespace from a previous run is deleted first.
set -euo pipefail

DURATION_S=${1:-180}
PODS=12              # = completions/parallelism in job.yaml
TOTAL_RPS=100
P95_TARGET_MS=300
MIN_RATE_SHARE=0.95  # fewer samples = k6 dropped iterations, the target rate was not held
START_MARGIN_S=90    # time for all pods to pull the image and start
NS=loadtest
JOB=k6-catalog-list
DIR=$(cd "$(dirname "$0")" && pwd)
OUT=$(mktemp -d)
BG_PIDS=()
KEEP_NS=true         # until samples are collected - failed pods stay inspectable

# Seconds from now until epoch $1, never below 1: a negative kubectl --timeout
# means "wait a week" and a negative sleep is an error.
secs_until() { local t=$(( $1 - $(date +%s) )); echo $(( t < 1 ? 1 : t )); }

cleanup() {
  for pid in "${BG_PIDS[@]}"; do kill "$pid" 2>/dev/null || true; done
  if [ "$KEEP_NS" = true ]; then
    echo "Namespace $NS kept for inspection (kubectl logs -n $NS -l job-name=$JOB); remove: kubectl delete namespace $NS" >&2
  else
    kubectl delete namespace "$NS" --ignore-not-found --wait=false >/dev/null
  fi
}

ENVOY_SVC=$(kubectl get svc -n envoy-gateway-system -o name \
  -l gateway.envoyproxy.io/owning-gateway-name=micromart,gateway.envoyproxy.io/owning-gateway-namespace=micromart)
ENVOY_SVC=${ENVOY_SVC#service/}
if [ -z "$ENVOY_SVC" ]; then
  echo "Envoy Service for Gateway micromart not found - run deploy-local.sh first" >&2
  exit 1
fi

if kubectl get namespace "$NS" >/dev/null 2>&1; then
  echo "Removing leftover namespace $NS from a previous run..."
  kubectl delete namespace "$NS" --wait=true --timeout=120s >/dev/null
fi
kubectl create namespace "$NS" >/dev/null
trap cleanup EXIT

kubectl create configmap k6-scenario -n "$NS" --from-file="$DIR/catalog-list.js" >/dev/null
START_AT=$(( $(date +%s) + START_MARGIN_S ))
kubectl create configmap k6-params -n "$NS" \
  --from-literal=BASE_URL="http://$ENVOY_SVC.envoy-gateway-system" \
  --from-literal=HOST_HEADER=micromart.local \
  --from-literal=PODS="$PODS" --from-literal=TOTAL_RPS="$TOTAL_RPS" \
  --from-literal=DURATION_S="$DURATION_S" --from-literal=START_AT="$START_AT" >/dev/null
kubectl apply -f "$DIR/job.yaml" >/dev/null

echo "k6: $PODS pods x $TOTAL_RPS/$PODS RPS for ${DURATION_S}s, start at $(date -d "@$START_AT" +%T 2>/dev/null || echo "$START_AT")"
READY_DEADLINE=$(( START_AT - 5 ))
# kubectl wait -l errors out while no pod matches yet - let the Job create them first.
until [ "$(kubectl get pods -n "$NS" -l job-name=$JOB -o name | wc -l)" -eq "$PODS" ]; do
  if [ "$(date +%s)" -ge "$READY_DEADLINE" ]; then
    echo "Job did not create $PODS pods before START_AT" >&2
    exit 1
  fi
  sleep 1
done
if ! kubectl wait -n "$NS" --for=condition=Ready pod -l job-name=$JOB \
    --timeout="$(secs_until "$READY_DEADLINE")s" >/dev/null; then
  echo "Not all k6 pods started before START_AT - increase START_MARGIN_S" >&2
  exit 1
fi
# START_AT comes from this machine's clock, pods compare it against the
# cluster VM's clock (Docker Desktop VM can drift, e.g. after sleep).
SKEW=$(( $(kubectl exec -n "$NS" "job/$JOB" -- date +%s) - $(date +%s) ))
if [ "${SKEW#-}" -gt 2 ]; then
  echo "WARNING: cluster clock is ${SKEW}s off this machine - pods will not start in sync" >&2
fi
echo "HPA catalog-api before: $(kubectl get hpa catalog-api -n micromart -o jsonpath='{.status.currentReplicas}') replica(s)"

watch_hpa() {
  while true; do
    printf '%s %s %s%%\n' "$(date +%T)" \
      "$(kubectl get hpa catalog-api -n micromart -o jsonpath='{.status.currentReplicas}')" \
      "$(kubectl get hpa catalog-api -n micromart -o jsonpath='{.status.currentMetrics[0].resource.current.averageUtilization}')" \
      >>"$OUT/hpa.log"
    sleep 15
  done
}
# stderr dropped: killing the loop mid-kubectl makes kubectl complain about
# its closed output pipe after the report is already printed.
watch_hpa 2>/dev/null &
BG_PIDS+=($!)
# Snapshot of real consumption under load - input for resource-footprint.md (step 10).
( sleep "$(secs_until $(( START_AT + DURATION_S * 2 / 3 )))"; kubectl top pod -n micromart >"$OUT/top-under-load.txt" ) &
BG_PIDS+=($!)

# Poll instead of `kubectl wait --for=condition=Complete`: with backoffLimit 0
# one failed pod fails the Job, and that should end the run right away.
END_DEADLINE=$(( START_AT + DURATION_S + 120 ))
while true; do
  CONDITIONS=" $(kubectl get job $JOB -n "$NS" -o jsonpath='{.status.conditions[?(@.status=="True")].type}') "
  case "$CONDITIONS" in
    *" Complete "*) break ;;
    *" Failed "*) echo "k6 Job failed:" >&2; kubectl get pods -n "$NS" >&2; exit 1 ;;
  esac
  if [ "$(date +%s)" -ge "$END_DEADLINE" ]; then
    echo "k6 Job did not complete in time:" >&2
    kubectl get pods -n "$NS" >&2
    exit 1
  fi
  sleep 5
done

for i in $(seq 0 $(( PODS - 1 ))); do
  kubectl logs -n "$NS" -l "job-name=$JOB,batch.kubernetes.io/job-completion-index=$i" \
    --tail=-1 >"$OUT/k6-$i.csv"
done
grep -h '^http_req_duration,' "$OUT"/k6-*.csv >"$OUT/samples.csv" || true
if [ ! -s "$OUT/samples.csv" ]; then
  echo "No http_req_duration samples in k6 logs ($OUT)" >&2
  exit 1
fi
KEEP_NS=false

# CSV columns: metric_name,timestamp(epoch s),metric_value(ms),status - the
# layout follows the enabled system tags (--system-tags=status in job.yaml),
# so $4 is status only while that flag stays as it is.
cut -d, -f3 "$OUT/samples.csv" | sort -g >"$OUT/durations.txt"
awk -F, -v target="$P95_TARGET_MS" -v sorted="$OUT/durations.txt" \
    -v expected=$(( TOTAL_RPS * DURATION_S )) -v min_share="$MIN_RATE_SHARE" '
  { n++; if ($4 != "200") err++; if ($4 == "429") rl++
    if (min == "" || $2 < min) min = $2; if ($2 > max) max = $2 }
  END {
    i = 0
    while ((getline d < sorted) > 0) { v[++i] = d }
    # Nearest-rank percentile: ceil(n * p)-th smallest sample.
    p50 = v[int(n * 0.50 + 0.999)]; p95 = v[int(n * 0.95 + 0.999)]; p99 = v[int(n * 0.99 + 0.999)]
    printf "requests: %d of %d expected (%.1f%%), ~%.1f RPS\n", n, expected, 100 * n / expected, n / (max - min + 1)
    printf "non-200: %d (%.2f%%), of them 429: %d\n", err, 100 * err / n, rl
    printf "latency ms: p50 %.1f, p95 %.1f, p99 %.1f, max %.1f\n", p50, p95, p99, v[n]
    ok = (p95 < target && err / n < 0.01 && n >= min_share * expected)
    printf "NFR-PERF-01 (p95 < %d ms, errors < 1%%, rate held >= %d%%): %s\n", target, 100 * min_share, ok ? "PASS" : "FAIL"
    exit ok ? 0 : 1
  }' "$OUT/samples.csv" && VERDICT=0 || VERDICT=1

echo "HPA catalog-api during run (time replicas cpu):"
sed 's/^/  /' "$OUT/hpa.log"
echo "Raw samples, HPA log, kubectl top under load: $OUT"
exit "$VERDICT"
