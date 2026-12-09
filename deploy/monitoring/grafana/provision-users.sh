#!/bin/sh
# HSMT 3.1: TLĐ's read-only Grafana account (role Viewer — dashboards only, no Explore, no editing).
# Grafana has no file provisioning for users, so this one-shot container does it through the HTTP API with the admin
# account, every time the monitoring stack starts: the account is created, or its password and role are put back.
# Password from SH_GRAFANA_TLD_PASSWORD (.env, never in the repository).
set -eu

GRAFANA="${GRAFANA_URL:-http://grafana:3000}"
ADMIN="admin:${GF_SECURITY_ADMIN_PASSWORD:?missing GF_SECURITY_ADMIN_PASSWORD}"
LOGIN="${SH_GRAFANA_TLD_USER:-tld}"
PASSWORD="${SH_GRAFANA_TLD_PASSWORD:?missing SH_GRAFANA_TLD_PASSWORD}"

case "$PASSWORD" in
  *\"*|*\\*) echo "SH_GRAFANA_TLD_PASSWORD must not contain quotes or backslashes" >&2; exit 1 ;;
esac
[ "${#PASSWORD}" -ge 12 ] || { echo "SH_GRAFANA_TLD_PASSWORD: at least 12 characters" >&2; exit 1; }

i=0
until curl -fsS "$GRAFANA/api/health" >/dev/null 2>&1; do
  i=$((i + 1)); [ "$i" -lt 60 ] || { echo "Grafana did not come up" >&2; exit 1; }
  sleep 2
done

user_id() {
  curl -fsS -u "$ADMIN" "$GRAFANA/api/users/lookup?loginOrEmail=$LOGIN" 2>/dev/null | sed -n 's/^{"id":\([0-9][0-9]*\).*/\1/p'
}

ID="$(user_id || true)"
if [ -z "$ID" ]; then
  curl -fsS -u "$ADMIN" -H 'Content-Type: application/json' -X POST "$GRAFANA/api/admin/users" \
    -d "{\"name\":\"Cán bộ TLĐ (chỉ xem)\",\"login\":\"$LOGIN\",\"password\":\"$PASSWORD\"}" >/dev/null
  ID="$(user_id)"
  echo "Created Grafana viewer '$LOGIN'"
else
  curl -fsS -u "$ADMIN" -H 'Content-Type: application/json' -X PUT "$GRAFANA/api/admin/users/$ID/password" \
    -d "{\"password\":\"$PASSWORD\"}" >/dev/null
  echo "Grafana viewer '$LOGIN' already there, password synced"
fi
# Viewer in the main organisation, never more
curl -fsS -u "$ADMIN" -H 'Content-Type: application/json' -X PATCH "$GRAFANA/api/org/users/$ID" -d '{"role":"Viewer"}' >/dev/null
curl -fsS -u "$ADMIN" -H 'Content-Type: application/json' -X PUT "$GRAFANA/api/admin/users/$ID/permissions" -d '{"isGrafanaAdmin":false}' >/dev/null
echo "Grafana viewer '$LOGIN' is Viewer"
