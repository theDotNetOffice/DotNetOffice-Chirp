// STEP 12 (Part 2): the same trending traffic, and we count who answered: the edge (nginx) or our API.
import http from 'k6/http';
import { sleep } from 'k6';
import { Rate } from 'k6/metrics';
import { BASE, user } from './common.js';
const edgeHit = new Rate('edge_cache_hit');
export const options = { vus: Number(__ENV.VUS || 200), duration: __ENV.DURATION || '45s' };
export default function () {
  const r = http.get(`${BASE}/api/trending`, { headers: { 'X-User-Id': String(user()) }, timeout: '30s', tags: { name: '/api/trending' } });
  edgeHit.add(r.headers['X-Edge-Cache'] === 'HIT');
  sleep(0.1);
}
