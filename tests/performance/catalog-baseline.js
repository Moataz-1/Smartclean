import http from 'k6/http';
import { check, sleep } from 'k6';

const BASE_URL = 'https://localhost:7252';

export const options = {
    scenarios: {
        catalog: {
            executor: 'per-vu-iterations',
            vus: 5,
            iterations: 10,
            maxDuration: '1m',
        },
    },

    thresholds: {
        http_req_failed: ['rate==0'],
        checks: ['rate==1'],
        'http_req_duration{endpoint:products}': ['p(95)<500'],
        'http_req_duration{endpoint:categories}': ['p(95)<500'],
    },
};

export function setup() {
    if (!__ENV.SMARTCLEAN_PERF_EMAIL ||
        !__ENV.SMARTCLEAN_PERF_PASSWORD) {
        throw new Error('Test credentials are required.');
    }

    const csrf = http.get(
        `${BASE_URL}/api/Account/csrf-token`
    );

    if (csrf.status !== 200) {
        throw new Error('CSRF request failed.');
    }

    const login = http.post(
        `${BASE_URL}/api/Account/login`,
        JSON.stringify({
            email: __ENV.SMARTCLEAN_PERF_EMAIL,
            password: __ENV.SMARTCLEAN_PERF_PASSWORD,
        }),
        {
            headers: {
                'Content-Type': 'application/json',
                'X-CSRF-TOKEN': csrf.json('csrfToken'),
            },
        }
    );

    if (login.status !== 200) {
        throw new Error(`Login failed: ${login.status}`);
    }

    const cookies = login.cookies['__Host-Smartclean.Auth'];

    if (!cookies || cookies.length === 0) {
        throw new Error('Authentication cookie is missing.');
    }

    return {
        authCookie: cookies[0].value,
    };
}

export default function (data) {
    const cookies = {
        '__Host-Smartclean.Auth': data.authCookie,
    };

    const products = http.get(
        `${BASE_URL}/api/Products/get-all?PageNumber=1&pageSize=10`,
        {
            cookies,
            tags: { endpoint: 'products' },
        }
    );

    check(products, {
        'Products status is 200': r => r.status === 200,
        'Products data is valid': r =>
            r.status === 200 && Array.isArray(r.json('data')),
    });

    const categories = http.get(
        `${BASE_URL}/api/Categorys/get-all`,
        {
            cookies,
            tags: { endpoint: 'categories' },
        }
    );

    check(categories, {
        'Categories status is 200': r => r.status === 200,
        'Categories data is valid': r =>
            r.status === 200 && Array.isArray(r.json()),
    });

    sleep(1);
}