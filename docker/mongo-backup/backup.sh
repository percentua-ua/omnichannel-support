#!/bin/sh
# Dumps the whole MongoDB instance to /backups/supporthub-<date>_<time>.archive.gz. Run by cron, or on demand by
# scripts/dev/backup-mongo.ps1. Archives are kept until deleted by hand.
# BACKUP_DB set (on-demand only): dumps just that database to /backups/supporthub-<db>-<date>_<time>.archive.gz.
set -eu

uri="${1:-$MONGO_URI}"
db="${BACKUP_DB:-}"
stamp="$(date +%Y-%m-%d_%H%M%S)"
if [ -n "$db" ]; then
  file="/backups/supporthub-$db-$stamp.archive.gz"
  set -- --db="$db"
else
  file="/backups/supporthub-$stamp.archive.gz"
  set --
fi

echo "$(date -Iseconds) MongoDB backup started -> $file"
# Dump to .partial first, so a failed dump never looks like a backup.
if ! mongodump --uri="$uri" "$@" --gzip --archive="$file.partial" --quiet; then
  rm -f "$file.partial"
  echo "$(date -Iseconds) MongoDB backup failed" >&2
  exit 1
fi
mv "$file.partial" "$file"
echo "$(date -Iseconds) MongoDB backup done ($(du -h "$file" | cut -f1))"
