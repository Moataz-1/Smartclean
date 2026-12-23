import http from 'k6/http';
import { check, sleep } from 'k6';

const BASE = 'https://localhost:7252';
export const options = {
    vus: 1,
    iterations: 5,
    thresholds: {
        iterations: ['count==5'],
        http_reqs: ['count==10'],
        checks: ['rate==1'],
        http_req_failed: ['rate==0'],
        'http_req_duration{endpoint:live}': ['p(95)<500'],
        'http_req_duration{endpoint:ready}': ['p(95)<1000'],
    },
};
export default function () {
    for (const endpoint of ['live', 'ready']) {
        const response = http.get(BASE + '/health/' + endpoint, { tags: { endpoint } });
        check(response, { [endpoint + ' healthy']: r => r.status === 200 && r.body.trim() === 'Healthy' });
    }
    sleep(1);
}
