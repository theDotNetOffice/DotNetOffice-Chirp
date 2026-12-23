// shared helpers for all load tests
import http from 'k6/http';
export const BASE = __ENV.BASE_URL || 'http://web';
export const rnd = (a, b) => a + Math.floor(Math.random() * (b - a + 1));
export const user = () => rnd(21, 20000);
export function get(path, uid) {
  return http.get(`${BASE}${path}`, { headers: { 'X-User-Id': String(uid ?? user()) }, timeout: '30s', tags: { name: path.replace(/\d+/g, '{id}') } });
}
