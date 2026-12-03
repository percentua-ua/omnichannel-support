# Daily MongoDB backup on a cron schedule (NFR-008, docs/backups.md). Build from repo root via docker compose.
FROM alpine:3.20

RUN apk add --no-cache mongodb-tools tzdata

COPY backup.sh restore.sh /usr/local/bin/
RUN chmod +x /usr/local/bin/backup.sh /usr/local/bin/restore.sh

# crond starts jobs with an almost empty environment, so the URI goes on the command line.
# Output goes to PID 1's stdout, which is what `docker compose logs` shows.
CMD echo "$MONGO_BACKUP_CRON /usr/local/bin/backup.sh '$MONGO_URI' > /proc/1/fd/1 2>&1" > /etc/crontabs/root \
 && echo "MongoDB backup scheduled: '$MONGO_BACKUP_CRON' (time zone ${TZ:-UTC})" \
 && exec crond -f -l 8
