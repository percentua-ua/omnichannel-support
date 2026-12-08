#!/bin/sh
# Writes the crontab from the environment and runs crond in the foreground.
#   KNOWLEDGE_SYNC_CRON  cron expression, default "0 3 * * *" (03:00 every day)
#   KNOWLEDGE_SYNC_API   API base URL, default http://api:8080
#   TZ                   time zone of the schedule, e.g. Europe/Kyiv (default UTC)
#   KNOWLEDGE_SYNC_TOKEN the API service token (Auth:ServiceToken, AUTH-026); sent as Authorization: Bearer
set -eu

schedule="${KNOWLEDGE_SYNC_CRON:-0 3 * * *}"
api="${KNOWLEDGE_SYNC_API:-http://api:8080}"

# crond starts jobs with an almost empty environment, so the token goes into a root-only header file that curl reads
# with -H @file; it never appears on a command line (visible in ps).
umask 077
printf "Authorization: Bearer %s
" "${KNOWLEDGE_SYNC_TOKEN:-}" > /run/knowledge-sync-header
if [ -z "${KNOWLEDGE_SYNC_TOKEN:-}" ]; then
  echo "KNOWLEDGE_SYNC_TOKEN is not set: the API will answer 401 (set Auth__ServiceToken in .env)" >&2
fi

# crond starts jobs with an almost empty environment, so the URL goes on the command line.
# Output goes to PID 1's stdout, which is what `docker compose logs` shows.
echo "$schedule /usr/local/bin/sync.sh '$api' > /proc/1/fd/1 2>&1" > /etc/crontabs/root

echo "Knowledge sync scheduled: '$schedule' (time zone ${TZ:-UTC}) -> every tenant of $api"
exec crond -f -l 8
