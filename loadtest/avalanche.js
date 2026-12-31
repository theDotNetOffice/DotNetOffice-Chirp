// AVALANCHE: steady reads of the 2,000 warmed hot posts. Watch "DB queries / s" when their TTL ends together.
import http from 'k6/http';
import { sleep } from 'k6';
import { BASE, get } from './common.js';
export const options = { vus: Number(__ENV.VUS || 60), duration: __ENV.DURATION || '150s' };
export function setup() { return { ids: http.get(`${BASE}/api/posts/hot-ids`).json() }; }
export default function (data) {
  const id = data.ids[Math.floor(Math.random() * data.ids.length)];
  get(`/api/posts/${id}`);
  sleep(0.05);
}
