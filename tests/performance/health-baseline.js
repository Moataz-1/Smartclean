import http from 'k6/http';
import { check, sleep } from 'k6';
import { Counter } from 'k6/metrics';
const base = 'https://localhost:7252';
const completed = new Counter('health_iterations');
export const options = {
  scenarios: { health: { executor: 'per-vu-iterations', vus: 5, iterations: 10, maxDuration: '1m' } },
  thresholds: {
    checks: ['rate==1'], http_req_failed: ['rate==0'],
    'http_req_duration{endpoint:live}': ['p(95)<500'],
    'http_req_duration{endpoint:ready}': ['p(95)<1000'],
    'http_reqs{endpoint:live}': ['count==50'], 'http_reqs{endpoint:ready}': ['count==50'],
    health_iterations: ['count==50'],
  },
};
export default function () {
  for (const endpoint of ['live', 'ready']) {
    const res = http.get(base + '/health/' + endpoint, { tags: { endpoint }, redirects: 0 });
    check(res, { [endpoint + ' healthy']: r => r.status === 200 && r.body.trim() === 'Healthy' });
  }
  completed.add(1);
  sleep(1);
}
