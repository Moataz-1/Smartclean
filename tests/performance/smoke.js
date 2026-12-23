import http from 'k6/http';
import { check, sleep } from 'k6';

export const options = {
    vus: 1,
    iterations: 5,

    thresholds: {
        http_req_failed: ['rate==0'],
        checks: ['rate==1'],
        http_req_duration: ['p(95)<1000'],
    },
};

export default function () {
    const live = http.get(
        'https://localhost:7252/health/live'
    );

    check(live, {
        'Liveness status is 200': r => r.status === 200,
        'Liveness is healthy': r => r.body.trim() === 'Healthy',
    });

    const ready = http.get(
        'https://localhost:7252/health/ready'
    );

    check(ready, {
        'Readiness status is 200': r => r.status === 200,
        'Readiness is healthy': r => r.body.trim() === 'Healthy',
    });

    sleep(1);
}