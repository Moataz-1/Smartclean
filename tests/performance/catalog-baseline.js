import http from 'k6/http';
import { check, sleep } from 'k6';

const BASE = 'https://localhost:7252';
const vus = Number(__ENV.PERF_VUS || '5');
if (![5, 10, 20].includes(vus)) throw new Error('Allowed local test sizes: 5, 10, 20 VUs.');
// Respect the unchanged production limiter of 120 requests/minute/IP.
const iterations = 5;
const pauseSeconds = vus === 20 ? 65 : vus === 10 ? 32 : 1;
const paths = {
    products: '/api/Products/get-all?PageNumber=1&pageSize=10',
    search: '/api/Products/get-all?PageNumber=1&pageSize=10&Search=Performance&Sort=PriceAsc',
    categories: '/api/Categorys/get-all',
    basket: '/api/Basket/get-basket-item',
};
export const options = {
    scenarios: {
        catalog: { executor: 'per-vu-iterations', vus, iterations, maxDuration: '7m' },
    },
    thresholds: {
        iterations: ['count==' + (vus * iterations)],
        checks: ['rate==1'],
        http_req_failed: ['rate==0'],
        ...Object.fromEntries(Object.keys(paths).flatMap(endpoint => [
            ['http_req_duration{endpoint:' + endpoint + '}', ['p(95)<500']],
            ['http_reqs{endpoint:' + endpoint + '}', ['count==' + (vus * iterations)]],
        ])),
    },
};

function valid(endpoint, r) {
    if (r.status !== 200) return false;
    try {
        const body = r.json();
        if (endpoint === 'categories') return Array.isArray(body) && body.length >= 20;
        if (endpoint === 'basket') return Array.isArray(body.items) && body.items.length === 1 && body.items[0].quantity === 2;
        return Array.isArray(body.data) && body.data.length === 10 && body.totalCount >= 1000;
    } catch (_) {
        return false;
    }
}

export function setup() {
    if (!__ENV.SMARTCLEAN_PERF_EMAIL || !__ENV.SMARTCLEAN_PERF_EMAIL.endsWith('@example.invalid') || !__ENV.SMARTCLEAN_PERF_PASSWORD) {
        throw new Error('Synthetic test credentials are required.');
    }
    const csrf = http.get(BASE + '/api/Account/csrf-token');
    if (csrf.status !== 200) throw new Error('CSRF request failed: ' + csrf.status);
    const login = http.post(BASE + '/api/Account/login', JSON.stringify({
        email: __ENV.SMARTCLEAN_PERF_EMAIL,
        password: __ENV.SMARTCLEAN_PERF_PASSWORD,
    }), { headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf.json('csrfToken') } });
    if (login.status !== 200) throw new Error('Login failed: ' + login.status);
    const cookies = login.cookies['__Host-Smartclean.Auth'];
    if (!cookies || !cookies.length) throw new Error('Auth cookie missing.');

    // Record cold/first requests separately, warm all query shapes, then measure steady state.
    for (let i = 1; i <= 3; i++) {
        for (const [endpoint, path] of Object.entries(paths)) {
            const response = http.get(BASE + path, { tags: { phase: 'warmup' } });
            if (!valid(endpoint, response)) throw new Error('Warm-up failed: ' + endpoint + ' status=' + response.status);
            console.log('Warm-up ' + i + ' ' + endpoint + ': ' + response.timings.duration.toFixed(2) + ' ms');
        }
    }
    return { authCookie: cookies[0].value };
}

export default function (data) {
    for (const [endpoint, path] of Object.entries(paths)) {
        const response = http.get(BASE + path, {
            cookies: { '__Host-Smartclean.Auth': data.authCookie },
            tags: { endpoint },
        });
        check(response, { [endpoint + ' returns expected data']: r => valid(endpoint, r) });
    }
    if (__ITER < iterations - 1) sleep(pauseSeconds);
}
