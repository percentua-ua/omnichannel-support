#!/bin/sh
# Provisions Seq from files: the SMTP email channel (when configured) and the templates in /templates.
# Runs in the datalust/seqcli image as the one-shot `seq-setup` Compose service; safe to re-run.
#
# Settings (environment, usually from .env):
#   SEQ_ALERT_EMAIL_TO   recipients, comma separated; empty = alerts show in Seq only
#   SEQ_SMTP_HOST, SEQ_SMTP_PORT (587), SEQ_SMTP_SECURITY (RequireTls | RequireStartTls | RequireImplicitTls | None),
#   SEQ_SMTP_USERNAME, SEQ_SMTP_PASSWORD, SEQ_SMTP_FROM (defaults to SEQ_SMTP_USERNAME)
set -eu

SEQ_URL="${SEQ_URL:-http://seq}"
STATE="${SEQ_SETUP_STATE:-/seqdata/seqcli-templates.state}"
CHANNEL_TITLE="SupportHub email alerts"
MAIL_APP="Seq.App.Mail.Smtp"
MAIL_APP_VERSION="1.2.0"

# The image ships the executable inside a folder that is itself named seqcli and on PATH.
SEQCLI="${SEQCLI:-/bin/seqcli/seqcli}"
seqcli_() { "$SEQCLI" "$@" -s "$SEQ_URL"; }
# Prints the "Id" of the first NDJSON line containing $1.
id_of() { grep -F "$1" | head -n 1 | grep -o '"Id":"[^"]*"' | tail -n 1 | cut -d'"' -f4; }

i=0
until seqcli_ app list >/dev/null 2>&1; do
  i=$((i + 1))
  [ "$i" -ge 30 ] && { echo "Seq at $SEQ_URL is not reachable" >&2; exit 1; }
  sleep 2
done

# `docker compose up seq-setup` restarts the same container, so clear the previous run's copy first.
rm -rf /tmp/templates
cp -r /templates /tmp/templates
args=""

if [ -n "${SEQ_SMTP_USERNAME:-}" ] && [ -z "${SEQ_SMTP_PASSWORD:-}" ]; then
  echo "SEQ_SMTP_USERNAME is set but SEQ_SMTP_PASSWORD is empty; skipping the email channel" >&2
  SEQ_ALERT_EMAIL_TO=""
fi

if [ -n "${SEQ_ALERT_EMAIL_TO:-}" ] && [ -n "${SEQ_SMTP_HOST:-}" ]; then
  app_id=$(seqcli_ app list --json | id_of "\"$MAIL_APP\"" || true)
  if [ -z "$app_id" ]; then
    app_id=$(seqcli_ app install --package-id "$MAIL_APP" --version "$MAIL_APP_VERSION" --json | id_of '"Id"')
  fi

  # Settings may have changed since the last run: create a fresh channel, point the alerts at it, then drop the old one.
  old_ids=$(seqcli_ appinstance list --json | grep -F "\"Title\":\"$CHANNEL_TITLE\"" | grep -o '"Id":"appinstance-[^"]*"' | cut -d'"' -f4 || true)
  new_id=$(seqcli_ appinstance create -t "$CHANNEL_TITLE" --app "$app_id" \
    -p "Host=$SEQ_SMTP_HOST" \
    -p "Port=${SEQ_SMTP_PORT:-587}" \
    -p "ProtocolSecurity=${SEQ_SMTP_SECURITY:-RequireTls}" \
    -p "Username=${SEQ_SMTP_USERNAME:-}" \
    -p "Password=${SEQ_SMTP_PASSWORD:-}" \
    -p "From=${SEQ_SMTP_FROM:-${SEQ_SMTP_USERNAME:-seq@supporthub.local}}" \
    -p "To=$SEQ_ALERT_EMAIL_TO" \
    --json | id_of '"Id":"appinstance-')
  args="-g notificationAppInstanceId=$new_id"
  echo "Email channel $new_id sends alerts to $SEQ_ALERT_EMAIL_TO via $SEQ_SMTP_HOST"
else
  # No email configured: import the alerts without a notification channel and drop any earlier channel.
  old_ids=$(seqcli_ appinstance list --json | grep -F "\"Title\":\"$CHANNEL_TITLE\"" | grep -o '"Id":"appinstance-[^"]*"' | cut -d'"' -f4 || true)
  for f in /tmp/templates/alert-*.template; do
    awk '/"NotificationChannels": \[/ { print "  \"NotificationChannels\": [],"; skip = 1; next }
         skip && /^  \],?$/ { skip = 0; next }
         !skip' "$f" > "$f.tmp" && mv "$f.tmp" "$f"
  done
  echo "SEQ_ALERT_EMAIL_TO or SEQ_SMTP_HOST not set; alerts will show in Seq only"
fi

# shellcheck disable=SC2086 # $args is intentionally split into flag and value.
seqcli_ template import -i /tmp/templates --state "$STATE" $args

for id in $old_ids; do
  seqcli_ appinstance remove -i "$id" >/dev/null && echo "Removed previous email channel $id"
done
echo "Seq setup done"
