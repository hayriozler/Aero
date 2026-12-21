#!/usr/bin/env bash
# Runs on the server (from the deploy workflow, or by hand): pulls the images of IMAGE_TAG, then starts the stack.
#   ./deploy/deploy.sh GHCR_USER < token-file          pulls from ghcr.io (the first line of stdin is the token)
#   ./deploy/deploy.sh                                   (no argument) the images are already here / public: no login
# It reads deploy/.env (IMAGE_REPO, IMAGE_TAG and the settings). Nothing is stopped before the new images are pulled, so a
# failing pull leaves the running stack as it was. Data volumes are never removed.
set -euo pipefail

cd "$(dirname "$0")/.."
env_file=deploy/.env
[ -f "$env_file" ] || { echo "deploy/.env is missing" >&2; exit 1; }

project=${AERO_PROJECT:-aero}
compose=(docker compose -p "$project" -f deploy/docker-compose.yml --env-file "$env_file")
tag=$(grep -E '^IMAGE_TAG=' "$env_file" | cut -d= -f2-)

if [ $# -ge 1 ]; then
  read -r token
  # A throwaway docker config: the token is not left in ~/.docker/config.json.
  DOCKER_CONFIG=$(mktemp -d)
  export DOCKER_CONFIG
  trap 'rm -rf "$DOCKER_CONFIG"' EXIT
  printf '%s\n' "$token" | docker login ghcr.io -u "$1" --password-stdin
fi

echo "== pulling $tag"
"${compose[@]}" pull --quiet --policy missing

previous=$(cat deploy/.deployed-tag 2>/dev/null || true)

report_failure() {
  echo "== deployment of $tag failed" >&2
  "${compose[@]}" ps -a >&2 || true
  # Logs of what failed or is unhealthy, without secrets (the services do not log them).
  for service in $("${compose[@]}" ps -a --format $'{{.Service}}\t{{.State}}\t{{.Health}}\t{{.ExitCode}}' | awk -F '\t' '($2=="exited" && $4!=0) || $3=="unhealthy" {print $1}'); do
    echo "---- $service" >&2
    "${compose[@]}" logs --tail 40 "$service" >&2 || true
  done
  echo "Previous tag: ${previous:-none}. To go back run the workflow with image_tag=${previous:-<tag>} (see docs/deploy.md)." >&2
}
trap report_failure ERR

# rabbitmq, the migrations in order (PostgreSQL is external), then the services.
# `--wait` returns when everything is running and healthy and the one-shot jobs finished with exit code 0.
echo "== starting Flight + FIDS"
"${compose[@]}" up -d --remove-orphans --wait --wait-timeout 900

[ -n "$previous" ] && [ "$previous" != "$tag" ] && echo "$previous" > deploy/.previous-tag
echo "$tag" > deploy/.deployed-tag

echo "== removing Aero images (the ones the workflow labels) that no container uses and that are older than 7 days; volumes and other images are not touched"
docker image prune -af --filter "until=168h" --filter "label=org.opencontainers.image.revision" >/dev/null || true
docker ps --format 'table {{.Names}}\t{{.Status}}\t{{.Image}}'
echo "== deployed $tag"
