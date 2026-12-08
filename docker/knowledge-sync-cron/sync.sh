#!/bin/sh
# Queues an incremental knowledge sync for every tenant. 202 = queued, 409 = one is already queued or the tenant has no
# knowledge source; both are fine. A failing tenant doesn't stop the others; the run exits 1 if any failed.
set -u

api="$1"
now() { date -Iseconds; }
# "Authorization: Bearer <token>", written root-only by entrypoint.sh from KNOWLEDGE_SYNC_TOKEN (AUTH-026). curl reads
# it from the file, so the token is not on the command line.
auth=@/run/knowledge-sync-header

json=$(curl -sS --fail --max-time 30 -H "$auth" "$api/api/tenants") || {
  echo "$(now) knowledge sync: could not list tenants ($api/api/tenants)" >&2
  exit 1
}
tenants=$(printf '%s' "$json" | jq -r '.[].id') || {
  echo "$(now) knowledge sync: the tenant list is not valid JSON ($api/api/tenants)" >&2
  exit 1
}
if [ -z "$tenants" ]; then
  echo "$(now) knowledge sync: the tenant list is empty ($api/api/tenants)" >&2
  exit 1
fi

failed=0
for tenant in $tenants; do
  url="$api/api/t/$tenant/knowledge/sync"
  status=$(curl -sS -o /dev/null -w '%{http_code}' --max-time 30 \
    -X POST -H "$auth" -H 'Content-Type: application/json' -d '{"full":false}' "$url") || status="unreachable"
  case "$status" in
    202) echo "$(now) knowledge sync queued for $tenant" ;;
    409) echo "$(now) knowledge sync not queued for $tenant (already queued, or no knowledge source)" ;;
    *)
      echo "$(now) knowledge sync request failed for $tenant: $status ($url)" >&2
      failed=1
      ;;
  esac
done
exit "$failed"
