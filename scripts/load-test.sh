#!/usr/bin/env bash
# Usage: ./scripts/load-test.sh feed   [-e RETRY=jitter]
cd "$(dirname "$0")/.."
TEST=${1:?test name}; shift
docker compose --profile tools run --rm k6 run "$@" "/scripts/$TEST.js"
