#!/usr/bin/env bash
# Checks the running compose stack from the outside: health, a real page, tracing header and input validation.
set -euo pipefail
base=${1:-http://127.0.0.1:8080}

for _ in $(seq 60); do
  curl -fs "$base/health/ready" > /dev/null 2>&1 && break
  sleep 2
done
curl -fsS "$base/health/ready"; echo

url="$base/api/v1/accounts/1/statement?from=2026-03-01&to=2026-03-31&pageSize=2"
response=$(curl -fsS -i -H "X-Correlation-Id: smoke-test-0001" "$url")
echo "$response"
grep -qi "x-correlation-id: smoke-test-0001" <<< "$response"
grep -q '"nextCursor":"' <<< "$response"

status=$(curl -s -o /dev/null -w '%{http_code}' "$url&cursor=broken")
[[ "$status" == 400 ]] || { echo "Expected 400 for a broken cursor, got $status"; exit 1; }
echo "Smoke test passed"
