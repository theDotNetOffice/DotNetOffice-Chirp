// PRODUCTION: a realistic mix. Stop Redis in the middle (scripts/redis-down) and watch the app stay up.
import { sleep } from 'k6';
import { get, rnd } from './common.js';
export const options = { vus: Number(__ENV.VUS || 100), duration: __ENV.DURATION || '90s' };
const ACTIVE = Number(__ENV.ACTIVE || 500);
export default function () {
  const r = Math.random();
  if (r < 0.5) get(`/api/feed/${21 + Math.floor(Math.random() * ACTIVE)}`);
  else if (r < 0.8) get('/api/trending');
  else get(`/api/users/${rnd(1, 2000)}`);
  sleep(0.2);
}
