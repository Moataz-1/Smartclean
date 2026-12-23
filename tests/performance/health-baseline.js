import http from 'k6/http';
import { check, sleep } from 'k6';

export const options = {
    scenarios: {
        health: {
            executor: 'per-vu-iterations',
            vus: 5,
            iterations: 10,
            maxDuration: '1m',
        },
    },

    thresholds: {
        http_req_failed: ['rate==0'],
        checks: ['rate==1'],
        'http_req_duration{endpoint:live}': ['p(95)<500'],
        'http_req_duration{endpoint:ready}': ['p(95)<1000'],
    },
};

export default function () {
    const live = http.get(
        'https://localhost:7252/health/live',
        { tags: { endpoint: 'live' } }
    );

    check(live, {
        'Liveness healthy': r =>
            r.status === 200 && r.body.trim() === 'Healthy',
    });

    const ready = http.get(
        'https://localhost:7252/health/ready',
        { tags: { endpoint: 'ready' } }
    );

    check(ready, {
        'Readiness healthy': r =>
            r.status === 200 && r.body.trim() === 'Healthy',
    });

    sleep(1);
}