# Calls POST /api/knowledge/sync on a cron schedule (ADR 0013). Build from repo root via docker compose.
FROM alpine:3.20

RUN apk add --no-cache curl tzdata

COPY entrypoint.sh sync.sh /usr/local/bin/
RUN chmod +x /usr/local/bin/entrypoint.sh /usr/local/bin/sync.sh

ENTRYPOINT ["/usr/local/bin/entrypoint.sh"]
