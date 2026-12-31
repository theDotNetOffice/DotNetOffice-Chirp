// Home feed under load: 150 users refreshing their feed.  docker compose run --rm k6 run /scripts/feed.js
import { sleep } from 'k6';
import { get, user } from './common.js';
export const options = {
  stages: [{ duration: '15s', target: Number(__ENV.VUS || 150) }, { duration: __ENV.HOLD || '45s', target: Number(__ENV.VUS || 150) }, { duration: '5s', target: 0 }],
};
// a "small world": 500 active users, so repeat visits can hit the cache
const ACTIVE = Number(__ENV.ACTIVE || 500);
export default function () {
  get(`/api/feed/${21 + Math.floor(Math.random() * ACTIVE)}`);
  sleep(0.2);
}
