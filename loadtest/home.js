// FAN-OUT: the home page calls profile + feed + trending + who-to-follow. Look at p95/p99 in the summary.
import { sleep } from 'k6';
import { get } from './common.js';
export const options = { vus: Number(__ENV.VUS || 40), duration: __ENV.DURATION || '45s' };
const ACTIVE = Number(__ENV.ACTIVE || 500);
export default function () {
  get(`/api/home/${21 + Math.floor(Math.random() * ACTIVE)}`);
  sleep(0.3);
}
