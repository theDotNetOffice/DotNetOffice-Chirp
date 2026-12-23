// STEP 12 (Part 6): a viral post. Everybody presses like at the same time.
import http from 'k6/http';
import { sleep } from 'k6';
import { BASE, rnd, user } from './common.js';
export const options = { vus: Number(__ENV.VUS || 200), duration: __ENV.DURATION || '40s' };
export default function () {
  const id = Math.random() < 0.8 ? 1 : rnd(1, 50);   // one viral post + a few popular ones
  http.post(`${BASE}/api/posts/${id}/like`, '{}', { headers: { 'X-User-Id': String(user()), 'Content-Type': 'application/json' }, timeout: '30s', tags: { name: '/api/posts/{id}/like' } });
  sleep(0.05);
}
