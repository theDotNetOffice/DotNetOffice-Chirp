// FAN-OUT ON WRITE vs READ: normal users post while everybody reads their feed.
import http from 'k6/http';
import { sleep } from 'k6';
import { BASE, get, rnd } from './common.js';
export const options = { vus: Number(__ENV.VUS || 80), duration: __ENV.DURATION || '45s' };
const ACTIVE = Number(__ENV.ACTIVE || 500);
export default function () {
  if (Math.random() < 0.05) {
    const author = rnd(21, 20000);
    http.post(`${BASE}/api/posts`, JSON.stringify({ authorId: author, text: 'load test chirp #caching' }), { headers: { 'Content-Type': 'application/json', 'X-User-Id': String(author) } });
  } else {
    get(`/api/feed/${21 + Math.floor(Math.random() * ACTIVE)}`);
  }
  sleep(0.2);
}
