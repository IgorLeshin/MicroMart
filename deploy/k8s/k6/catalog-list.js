// NFR-PERF-01 scenario for ONE of the k6 pods (docs/04 "Нагрузочный тест
// (k6)"): the pods together produce TOTAL_RPS, each pod its own client IP
// and so its own Gateway rate-limit bucket (NFR-SEC-03). No thresholds here:
// percentiles do not add up across pods, the verdict comes from
// run-load-test.sh over the merged raw samples.
import http from 'k6/http';

const BASE_URL = __ENV.BASE_URL;
const HOST_HEADER = __ENV.HOST_HEADER;
const PODS = Number(__ENV.PODS);
const TOTAL_RPS = Number(__ENV.TOTAL_RPS);
const DURATION_S = Number(__ENV.DURATION_S);

if (!BASE_URL || !HOST_HEADER || !(PODS > 0) || !(TOTAL_RPS > 0) || !(DURATION_S > 0)) {
  throw new Error('BASE_URL, HOST_HEADER, PODS, TOTAL_RPS, DURATION_S must be set (k6-params ConfigMap)');
}

export const options = {
  discardResponseBodies: true,
  scenarios: {
    catalogList: {
      // Open model: requests keep arriving at the set rate even when the
      // system slows down - a closed model (fixed VUs) would quietly lower
      // the rate and hide exactly the latency NFR-PERF-01 is about.
      executor: 'constant-arrival-rate',
      // TOTAL_RPS per PODS seconds = TOTAL_RPS / PODS per second from this pod
      // (100 / 12 = ~8.3 RPS, at most 84 per 10s rate-limit window of 100).
      rate: TOTAL_RPS,
      timeUnit: `${PODS}s`,
      duration: `${DURATION_S}s`,
      preAllocatedVUs: 10,
      maxVUs: 50,
    },
  },
};

export default function () {
  http.get(`${BASE_URL}/api/v1/products`, { headers: { Host: HOST_HEADER } });
}
