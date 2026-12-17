#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SRC="$ROOT/builds/"
# Override for another machine: GSB_SHARED_MOUNT=/path/to/mount ./sync-builds.sh
SHARED_MOUNT="${GSB_SHARED_MOUNT:-/run/media/tony/SHARED}"
DEST="$SHARED_MOUNT/GoScriptBuild-Builds/"

if [[ ! -d "$SHARED_MOUNT" ]]; then
  echo "Shared mount path not found: $SHARED_MOUNT"
  echo "Mount the SHARED partition first, then rerun sync-builds.sh."
  exit 1
fi

if ! findmnt -rn "$SHARED_MOUNT" >/dev/null 2>&1; then
  echo "Shared partition is not mounted at $SHARED_MOUNT"
  echo "Mount it first (or add an /etc/fstab entry for auto-mount), then rerun sync-builds.sh."
  exit 1
fi

if [[ ! -d "$SRC" ]]; then
  echo "Source builds directory not found: $SRC"
  exit 1
fi

mkdir -p "$DEST"

echo "Syncing builds from $SRC to $DEST"
rsync -rtv --delete --no-owner --no-group "$SRC" "$DEST"

echo "Build sync complete."
