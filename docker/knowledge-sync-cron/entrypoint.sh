#!/bin/sh
# Writes the crontab from the environment and runs crond in the foreground.
#   KNOWLEDGE_SYNC_CRON  cron expression, default "0 3 * * *" (03:00 every day)
#   KNOWLEDGE_SYNC_URL   sync endpoint, default http://api:8080/api/knowledge/sync
#   TZ                   time zone of the schedule, e.g. Europe/Kyiv (default UTC)
set -eu

schedule="${KNOWLEDGE_SYNC_CRON:-0 3 * * *}"
url="${KNOWLEDGE_SYNC_URL:-http://api:8080/api/knowledge/sync}"

# crond starts jobs with an almost empty environment, so the URL goes on the command line.
# Output goes to PID 1's stdout, which is what `docker compose logs` shows.
echo "$schedule /usr/local/bin/sync.sh '$url' > /proc/1/fd/1 2>&1" > /etc/crontabs/root

echo "Knowledge sync scheduled: '$schedule' (time zone ${TZ:-UTC}) -> $url"
exec crond -f -l 8
