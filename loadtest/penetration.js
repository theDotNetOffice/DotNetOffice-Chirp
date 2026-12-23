// PENETRATION: a bot asks for posts that don't exist (random 8-digit IDs).
//   FAKE=random : always a new fake ID (Bloom filter needed)
//   FAKE=repeat : the same 50 fake IDs again and again (null caching is enough)
import { sleep } from 'k6';
import { get, rnd } from './common.js';
export const options = { vus: Number(__ENV.VUS || 100), duration: __ENV.DURATION || '45s' };
const repeat = Array.from({ length: 50 }, () => rnd(10000000, 99999999));
export default function () {
  const id = (__ENV.FAKE || 'random') === 'repeat' ? repeat[Math.floor(Math.random() * repeat.length)] : rnd(10000000, 99999999);
  get(`/api/posts/${id}`);   // bots rotate user IDs
  sleep(0.05);
}
