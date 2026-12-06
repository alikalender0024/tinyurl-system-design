import http from 'k6/http';
import { check } from 'k6';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:5080';

export const options = {
  stages: [
    { duration: '5s', target: 50 },
    { duration: '15s', target: 50 },
    { duration: '5s', target: 0 },
  ],
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<50'],
  },
};

export function setup() {
  const payload = JSON.stringify({
    originalUrl: 'https://github.com/donnemartin/system-design-primer',
  });
  const res = http.post(`${BASE_URL}/api/urls`, payload, {
    headers: { 'Content-Type': 'application/json' },
  });

  check(res, { 'setup created short url': (r) => r.status === 201 });
  return { shortCode: res.json('shortCode') };
}

export default function (data) {
  const res = http.get(`${BASE_URL}/${data.shortCode}`, { redirects: 0 });

  check(res, {
    'status is 302': (r) => r.status === 302,
  });
}
