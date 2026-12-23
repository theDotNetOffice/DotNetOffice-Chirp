// THUNDERING HERD: a push notification -> 600 phones open the app in the same second.
//   RETRY=fixed  : every failed request retries after exactly 1 s  (retry storm)
//   RETRY=jitter : exponential backoff + random jitter, and respects Retry-After
import http from 'k6/http';
import { sleep } from 'k6';
import { BASE, user } from './common.js';
export const options = {
  scenarios: { herd: { executor: 'per-vu-iterations', vus: Number(__ENV.VUS || 600), iterations: 1, maxDuration: '90s' } },
};
const MODE = __ENV.RETRY || 'fixed';
export default function () {
  const uid = user();
  for (let attempt = 0; attempt < 8; attempt++) {
    const r = http.get(`${BASE}/api/home/${uid}`, { headers: { 'X-User-Id': String(uid) }, timeout: '30s', tags: { name: 'home', attempt: String(attempt) } });
    if (r.status === 200) return;
    if (MODE === 'fixed') sleep(1);
    else {
      const retryAfter = Number(r.headers['Retry-After'] || 0);
      const backoff = Math.min(16, 0.5 * Math.pow(2, attempt));     // 0.5, 1, 2, 4, 8, 16 s
      sleep(Math.max(retryAfter, Math.random() * backoff));            // "full jitter"
    }
  }
}
