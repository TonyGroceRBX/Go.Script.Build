#!/usr/bin/env bash
# Export Linux apps one at a time, then copy builds/ to the shared partition.
#
#   ./build-all.sh [CREATOR] [CLIENT] [SERVER]     (default: CREATOR)
#
# Each app goes to builds/linux/<App>/ through .gsb_build_one.sh. Installers are not built here.
# Set GSB_NO_SYNC=1 to skip sync-builds.sh.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")" && pwd)"
TIMEOUT_S="${GSB_EXPORT_TIMEOUT:-150}"

TARGETS=("$@")
[ "${#TARGETS[@]}" -gt 0 ] || TARGETS=(CREATOR)

for t in "${TARGETS[@]}"; do
  timeout -k 5 "${TIMEOUT_S}s" "$ROOT/.gsb_build_one.sh" "$t"
done

echo "Export complete: ${TARGETS[*]}"

if [ "${GSB_NO_SYNC:-0}" != "1" ]; then
  "$ROOT/sync-builds.sh"
fi
