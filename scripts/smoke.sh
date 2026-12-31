#!/usr/bin/env bash
# CI smoke test: start the whole stack and call every endpoint on several steps.
set -u
cd "$(dirname "$0")/.."
fail=0
check() { # check <expected-status> <method> <path> [json-body]
  local exp=$1 m=$2 p=$3 body=${4:-}
  if [ -n "$body" ]; then
    out=$(curl -s -o /tmp/body -w '%{http_code}' -X "$m" -H 'Content-Type: application/json' -H "X-User-Id: $((RANDOM + 1000))" -d "$body" "http://localhost:8080$p" -D /tmp/h)
  else
    out=$(curl -s -o /tmp/body -w '%{http_code}' -X "$m" -H "X-User-Id: $((RANDOM + 1000))" "http://localhost:8080$p" -D /tmp/h)
  fi
  cache=$(grep -i '^x-cache:' /tmp/h | tr -d '\r' | cut -d' ' -f2); srv=$(grep -i '^x-served-by:' /tmp/h | tr -d '\r' | cut -d' ' -f2)
  if [ "$out" = "$exp" ]; then echo "  ok   $out $m $p  [$cache $srv]"; else echo "  FAIL $out (want $exp) $m $p"; head -c 600 /tmp/body; echo; fail=1
    echo "::error::step $(grep CHIRP_STEP .env) $m $p -> $out: $(head -c 300 /tmp/body | tr '\n' ' ')"; fi
}
step() {
  sed -i "s/^CHIRP_STEP=.*/CHIRP_STEP=$1/" .env
  docker compose up -d --force-recreate api1 api2 >/dev/null 2>&1
  for i in $(seq 1 60); do curl -sf localhost:8080/api/step | grep -q "\"step\":$1" && break; sleep 2; done
  sleep 3
  echo "== STEP $1: $(curl -s localhost:8080/api/step)"
}
docker compose up -d --build
echo "waiting for the seed..."
for i in $(seq 1 120); do curl -sf localhost:8080/api/trending >/dev/null && break; sleep 3; done
for s in 0 1 2 3 5 8 9 10 11 12; do
  step $s
  check 200 GET /api/feed/21
  check 200 GET /api/feed/21
  check 200 GET /api/trending
  check 200 GET /api/home/21
  check 200 GET /api/users/21
  check 200 GET /api/users/random
  check 200 GET /api/posts/1
  check 404 GET /api/posts/99999999
  check 404 GET /api/posts/99999999
  check 200 GET /api/posts/hot-ids
  check 204 PUT /api/users/21/bio '{"bio":"smoke test bio"}'
  check 201 POST /api/posts '{"authorId":21,"text":"smoke test chirp"}'
  check 200 GET /m1/api/metrics
  check 200 GET /m2/api/metrics
  check 200 POST /api/admin/warm '{}'
  check 202 POST /api/posts/1/like '{}'
  check 200 GET /api/posts/1/comments
  check 201 POST /api/posts/1/comments '{"authorId":21,"text":"smoke reply"}'
  check 200 GET /api/posts/1/comments
  check 404 POST /api/posts/99999999/comments '{"authorId":21,"text":"nope"}'
  check 200 POST /api/posts/$((s+2))/retweet '{"userId":21}'
done
curl -s localhost:8080/api/posts/1/comments | grep -q "smoke reply" || { fail=1; echo "::error::new comment not visible (cache not invalidated?)"; }
echo "== step 12 extras"
h1=$(curl -s -D - -o /dev/null localhost:8080/api/trending | tr -d '\r'); sleep 0.3
h2=$(curl -s -D - -o /dev/null localhost:8080/api/trending | tr -d '\r')
echo "$h1" | grep -i "cache-control: public" >/dev/null || { fail=1; echo "::error::step 12 trending has no Cache-Control: $h1"; }
echo "$h2" | grep -i "x-edge-cache: HIT" >/dev/null || { fail=1; echo "::error::edge cache not HIT: $h2"; }
before=$(docker compose exec -T postgres psql -U chirp -d chirp -tAc "select likes from posts where id=2")
codes=""; for i in $(seq 1 25); do codes="$codes $(curl -s -o /dev/null -w '%{http_code}' -X POST -d '' -H "X-User-Id: $((100+i))" localhost:8080/api/posts/2/like)"; done
echo "like status codes:$codes"
sleep 5
after=$(docker compose exec -T postgres psql -U chirp -d chirp -tAc "select likes from posts where id=2")
echo "write-behind: likes $before -> $after"
if [ "$((after-before))" -ne 25 ]; then fail=1; echo "::error::write-behind lost likes: $before -> $after (codes:$codes)"
  docker compose exec -T redis redis-cli KEYS 'likes*' | while read -r l; do echo "::error::REDIS key $l"; done
  docker compose logs api1 api2 2>&1 | grep -iE "like|flush|write-behind" | tail -6 | while read -r l; do echo "::error::LIKELOG ${l:0:400}"; done
fi
curl -s localhost:8080/m1/api/metrics | grep -q '"lru"' || { fail=1; echo "::error::no lru stats in metrics"; }
echo "== redis down on step 11"
docker compose stop redis >/dev/null 2>&1; sleep 3
check 200 GET /api/feed/22
check 200 GET /api/trending
check 200 GET /api/users/22
docker compose start redis >/dev/null 2>&1
echo "== k6 quick run"
docker compose --profile tools run --rm k6 run -e VUS=20 -e HOLD=5s /scripts/feed.js > /tmp/k6.txt 2>&1; k=$?
grep -E "http_req_(duration|failed)|iterations" /tmp/k6.txt
if [ $k -ne 0 ]; then fail=1; echo "::error::k6 exit $k: $(tail -c 300 /tmp/k6.txt | tr '\n' ' ')"; fi
if [ $fail -ne 0 ]; then
  docker compose logs --tail=80 api1
  docker compose logs api1 api2 2>&1 | grep -iE "exception|error|fail" | head -8 | while read -r l; do echo "::error::LOG ${l:0:300}"; done
fi
exit $fail
