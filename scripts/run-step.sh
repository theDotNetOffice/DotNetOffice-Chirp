#!/usr/bin/env bash
# Usage: ./scripts/run-step.sh 3   (macOS / Linux)
set -e
cd "$(dirname "$0")/.."
STEP=${1:?step 0..12}
sed -i.bak "s/^CHIRP_STEP=.*/CHIRP_STEP=$STEP/" .env && rm -f .env.bak
docker compose up -d --build postgres redis web
docker compose up -d --force-recreate api1 api2
docker compose exec -T redis redis-cli FLUSHALL >/dev/null
until curl -sf http://localhost:8080/api/step | grep -q "\"step\":$STEP"; do sleep 2; done
echo "STEP $STEP ready: http://localhost:8080  and  http://localhost:8080/dashboard"
