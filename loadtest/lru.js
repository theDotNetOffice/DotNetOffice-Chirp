// STEP 12 (Part 11): people read the hottest posts much more than the rest,
// so our 500-item LRU keeps the popular ones and evicts the long tail.
import { sleep } from 'k6';
import http from 'k6/http';
import { BASE, get } from './common.js';
export const options = { vus: Number(__ENV.VUS || 100), duration: __ENV.DURATION || '40s' };
export function setup() { return { ids: http.get(`${BASE}/api/posts/hot-ids`).json() }; }
export default function (data) {
  const ids = data.ids;
  // skewed: most reads go to the first few hundred hot posts, some go to the long tail
  const i = Math.min(ids.length - 1, Math.floor(Math.pow(Math.random(), 3) * ids.length));
  get(`/api/posts/${ids[i]}`);
  sleep(0.05);
}
