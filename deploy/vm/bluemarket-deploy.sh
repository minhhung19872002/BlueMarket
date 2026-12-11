#!/bin/sh
# Update BlueMarket (https://bluemarket.bluestar.com.vn) on the shared VM to a pushed commit — the CD step of
# .github/workflows/deploy.yml. Installed on the VM as ~/apps/bluemarket-deploy.sh: a copy, so a commit cannot change
# what the deploy key runs. The GitHub Actions key is pinned to it in ~/.ssh/authorized_keys:
#   restrict,command="/home/hung/apps/bluemarket-deploy.sh" ssh-ed25519 ... github-actions-deploy-bluemarket
# so "<sha> pull" arrives in SSH_ORIGINAL_COMMAND.
# Nothing is ever built here (the VM is shared, 11 GB RAM, no swap): the images were built on GitHub Actions and pushed
# to GHCR; this script pulls them. Two lines on stdin: GHCR user, then a token that can read the packages.
# Kept as is: .env, seed-accounts.txt, backups/, bm.sh, DEPLOY-VM.md and every volume (the demo data stays).
set -eu
set -f
[ $# -gt 0 ] || set -- ${SSH_ORIGINAL_COMMAND:-}
set +f
rev="${1:-}"
mode="${2:-}"
usage() { echo "usage: bluemarket-deploy.sh <git sha> pull" >&2; exit 2; }
case "$rev" in *[!0-9a-f]* | "") usage ;; esac
[ "${#rev}" -eq 40 ] || usage
[ "$mode" = pull ] || usage
repo=minhhung19872002/BlueMarket
registry=ghcr.io/minhhung19872002
app="$HOME/apps/bluemarket"
exec 9> "$HOME/apps/bluemarket.lock"
flock 9
log=$(mktemp)
work=$(mktemp -d)
ghcr=$(mktemp -d)   # throwaway docker config for the GHCR login; ~/.docker belongs to every app on the VM
trap 'rm -rf "$log" "$work" "$ghcr"' EXIT
# Show the tail of a step's output; a failing step stops the deploy with its log (sh has no pipefail).
step() { echo "==> $*"; if ! "$@" > "$log" 2>&1; then tail -40 "$log"; echo "FAILED: $*" >&2; exit 1; fi; grep -vE "^ *$" "$log" | tail -3; }
cd "$app"

IFS= read -r ghcr_user && IFS= read -r ghcr_token || { echo "FAILED: pull needs '<user>' and '<token>' on stdin" >&2; exit 1; }
printf '%s' "$ghcr_token" | docker --config "$ghcr" login ghcr.io -u "$ghcr_user" --password-stdin > "$log" 2>&1 \
  || { tail -5 "$log"; echo "FAILED: docker login ghcr.io" >&2; exit 1; }

# 1. The compose files of that commit (only docker-compose.yml and deploy/ live here)
echo "==> compose files of $rev"
curl -fsSL -m 120 -H "Authorization: Bearer $ghcr_token" "https://api.github.com/repos/$repo/tarball/$rev" -o "$work/src.tgz" \
  || { echo "FAILED: download $rev" >&2; exit 1; }
mkdir "$work/src"
tar xzf "$work/src.tgz" -C "$work/src" --strip-components=1 --wildcards '*/docker-compose.yml' '*/deploy/*'
[ -f "$work/src/docker-compose.yml" ] && [ -f "$work/src/deploy/docker-compose.bluemarket-vm.yml" ] \
  || { echo "FAILED: $rev has no docker-compose.yml / deploy/docker-compose.bluemarket-vm.yml" >&2; exit 1; }

# 2. Images first: if a pull fails, nothing on the running site has changed yet
for svc in api web seller admin; do
  step docker --config "$ghcr" pull -q "$registry/bluemarket-$svc:$rev"
done

# 3. Database snapshot before the new API migrates the schema on start (the last 5 are kept)
mkdir -p backups
dump="backups/predeploy-$(echo "$rev" | cut -c1-7)-$(date +%Y%m%d-%H%M%S).dump"
echo "==> $dump"
if ! ./bm.sh exec -T postgres sh -c 'pg_dump -U "$POSTGRES_USER" -Fc "$POSTGRES_DB"' > "$dump" 2> "$log" || [ ! -s "$dump" ]; then
  tail -5 "$log"; rm -f "$dump"; echo "FAILED: database snapshot" >&2; exit 1
fi
chmod 600 "$dump"
ls -1t backups/predeploy-*.dump 2>/dev/null | tail -n +6 | xargs -r rm -f

# 4. Switch: compose files, image tags (the names compose expects), then restart what changed
rm -rf deploy.previous; cp -a deploy deploy.previous; cp docker-compose.yml deploy.previous/docker-compose.yml.base
rm -rf deploy; cp -a "$work/src/deploy" deploy; cp "$work/src/docker-compose.yml" docker-compose.yml
for svc in api web seller admin; do
  docker tag "$registry/bluemarket-$svc:$rev" "bluemarket/$svc:latest"
  docker rmi "$registry/bluemarket-$svc:$rev" > /dev/null || true   # drops the GHCR tag only
done
step ./bm.sh up -d --no-build --wait --wait-timeout 900 api web seller admin
# The gateway renders its templates only at start: recreate it so a changed deploy/nginx/*.conf applies
step ./bm.sh up -d --no-build --no-deps --force-recreate --wait --wait-timeout 120 nginx

i=0
until docker exec bluemarket-api-1 curl -fsS http://localhost:8080/health/ready 2>/dev/null | grep -q Healthy; do
  i=$((i+1)); [ "$i" -gt 60 ] && { echo "FAILED: /health/ready" >&2; ./bm.sh logs --tail 40 api >&2; exit 1; }
  sleep 5
done
echo "$rev" > REVISION
docker image prune -f > /dev/null
echo "Deployed $rev"
