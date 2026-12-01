#!/bin/sh
# Queues an incremental knowledge sync. 202 = queued, 409 = one is already queued; both are fine.
set -u

url="$1"
status=$(curl -sS -o /dev/null -w '%{http_code}' --max-time 30 \
  -X POST -H 'Content-Type: application/json' -d '{"full":false}' "$url") || status="unreachable"

case "$status" in
  202) echo "$(date -Iseconds) knowledge sync queued" ;;
  409) echo "$(date -Iseconds) knowledge sync already queued" ;;
  *)
    echo "$(date -Iseconds) knowledge sync request failed: $status ($url)"
    exit 1
    ;;
esac
