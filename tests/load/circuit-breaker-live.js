import http from 'k6/http';
import { check } from 'k6';

export const options = {
  vus: 50,
  duration: '20s',
  thresholds: {
    http_req_duration: ['p(95)<250'],
  },
};

const SHORT_CODE = __ENV.SHORT_CODE || '4c97';

export default function () {
  const res = http.get(`http://localhost:5080/${SHORT_CODE}`, {
    redirects: 0,
  });

  check(res, {
    'status is 302': (r) => r.status === 302,
  });
}
