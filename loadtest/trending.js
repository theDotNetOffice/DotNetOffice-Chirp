// The HOT KEY: everybody asks for trending at the same time (breakdown / stampede).
import { sleep } from 'k6';
import { get } from './common.js';
export const options = { vus: Number(__ENV.VUS || 200), duration: __ENV.DURATION || '60s' };
export default function () {
  get('/api/trending');
  sleep(0.1);
}
