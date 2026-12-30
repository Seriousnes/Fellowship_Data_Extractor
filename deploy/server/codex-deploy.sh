#!/usr/bin/env bash
# The one program the deploy key can run. setup.sh installs it as /usr/local/sbin/codex-deploy, owned by root.
#
#     env                  writes codex.env from stdin
#     compose <sha256>     fails when compose.yaml on the server has another hash
#     start <tag> <actor>  pulls the image with the registry token on stdin, and starts it
#     logs                 prints the container's last 80 lines
#     prune <tag>          removes old images, and keeps <tag> and the newest three
set -euo pipefail

dir=/opt/codex
image=ghcr.io/seriousnes/fellowship-codex

fail() { echo "codex-deploy: $1" >&2; exit 1; }

require_tag() { [[ "$1" =~ ^[0-9a-zA-Z][0-9a-zA-Z._-]{0,127}$ ]] || fail "not an image tag"; }

cd "$dir"
case "${1:-}" in
  env)
    next="$(mktemp "$dir/codex.env.XXXXXX")"
    trap 'rm -f "$next"' EXIT
    cat > "$next"
    [ -s "$next" ] || fail "codex.env is empty"
    chown ubuntu:ubuntu "$next"
    chmod 600 "$next"
    mv "$next" codex.env
    ;;
  compose)
    [ "$(sha256sum < compose.yaml | cut -d' ' -f1)" = "${2:-}" ] \
      || fail "deploy/compose.yaml differs from the server's copy. Copy it to $dir/compose.yaml as ubuntu, then deploy again."
    ;;
  start)
    tag="${2:-}"
    actor="${3:-}"
    require_tag "$tag"
    [[ "$actor" =~ ^[0-9a-zA-Z][][0-9a-zA-Z-]{0,63}$ ]] || fail "not a GitHub login"
    DOCKER_CONFIG="$(mktemp -d)"
    export DOCKER_CONFIG
    trap 'rm -rf "$DOCKER_CONFIG"' EXIT
    docker login ghcr.io -u "$actor" --password-stdin
    docker pull "$image:$tag"
    printf 'CODEX_TAG=%s\n' "$tag" > .env
    docker compose up -d --remove-orphans
    ;;
  logs)
    docker compose logs --tail 80
    ;;
  prune)
    deployed="${2:-}"
    require_tag "$deployed"
    tags=$(docker images "$image" --format '{{.CreatedAt}}\t{{.Tag}}' | sort -r | cut -f2 | grep -vx '<none>' || true)
    keep=$(printf '%s\n' "$tags" | awk 'NF && !seen[$0]++' | head -3)
    for tag in $tags; do
      if [ "$tag" = "$deployed" ]; then continue; fi
      if printf '%s\n' "$keep" | grep -qx "$tag"; then continue; fi
      echo "Removing ${image}:${tag}."
      docker rmi "${image}:${tag}" || true
    done
    ;;
  *)
    fail "unknown command"
    ;;
esac
