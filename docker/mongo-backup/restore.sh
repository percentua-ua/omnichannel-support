#!/bin/sh
# restore.sh <archive name> [mongorestore args...] - called by scripts/dev/restore-mongo.ps1.
set -eu
archive="$1"
shift
exec mongorestore --uri="$MONGO_URI" --gzip --archive="/backups/$archive" "$@"
