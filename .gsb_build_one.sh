#!/usr/bin/env bash
# Build and export one Linux app into its own folder: builds/linux/<App>/GoScriptBuild<App>
#
#   ./.gsb_build_one.sh CREATOR|CLIENT|SERVER ["<Godot preset>"] [<AppFolder>]
#
# The preset and folder default from the target: CREATOR -> "Creator Linux", Creator.
# Each app gets its own folder: they all emit data_GoScriptBuild_*/GoScriptBuild.dll and
# overwrite each other otherwise.
#
# Exits non-zero if the C# build fails, the Godot export fails, the exported files are
# missing, or the export log has an unexpected error (scripts/check-log.sh).
# Full output: logs/build-<AppFolder>.log
#
# Environment: GODOT_BIN (default: godot), GSB_BUILD_DIR (default: <repo>/builds/linux),
#              GSB_LOG_DIR (default: <repo>/logs)
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
GODOT_BIN="${GODOT_BIN:-godot}"
BUILD_DIR="${GSB_BUILD_DIR:-$ROOT/builds/linux}"
LOG_DIR="${GSB_LOG_DIR:-$ROOT/logs}"

T="${1:-}"
case "$T" in
  CREATOR) DEF_PRESET="Creator Linux"; DEF_NAME="Creator" ;;
  CLIENT)  DEF_PRESET="Client Linux";  DEF_NAME="Client" ;;
  SERVER)  DEF_PRESET="Server Linux";  DEF_NAME="Server" ;;
  *) echo "usage: $0 CREATOR|CLIENT|SERVER [\"<Godot preset>\"] [<AppFolder>]" >&2; exit 2 ;;
esac
PRESET="${2:-$DEF_PRESET}"
NAME="${3:-$DEF_NAME}"
OUTDIR="$BUILD_DIR/$NAME"
OUT="$OUTDIR/GoScriptBuild$NAME"
LOG="$LOG_DIR/build-$NAME.log"

case "$OUTDIR/" in
  "$ROOT/GoScriptBuild/"*) echo "Refusing to export inside GoScriptBuild/ ($OUTDIR). Use builds/linux/." >&2; exit 2 ;;
  /tmp/*) echo "Refusing to export into /tmp ($OUTDIR): it is a small RAM disk." >&2; exit 2 ;;
esac

command -v dotnet >/dev/null || { echo "dotnet not found on PATH" >&2; exit 2; }
command -v "$GODOT_BIN" >/dev/null || { echo "Godot not found: $GODOT_BIN (set GODOT_BIN)" >&2; exit 2; }

mkdir -p "$OUTDIR" "$LOG_DIR"
: >"$LOG"

cd "$ROOT/GoScriptBuild"
rm -rf bin obj

# MSBuild reads environment variables as properties, so a PT_BUILD_TARGET left in the shell
# would change this build. CLIENT builds with none (the csproj default).
unset PT_BUILD_TARGET
TARGET_PROP=()
if [ "$T" != "CLIENT" ]; then TARGET_PROP=("-p:PT_BUILD_TARGET=$T"); fi

echo "=== [$T] dotnet build (full log: $LOG)"
dotnet build GoScriptBuild.csproj -c ExportRelease ${TARGET_PROP[@]+"${TARGET_PROP[@]}"} -nologo -v q 2>&1 | tee -a "$LOG" | tail -n 5

# A fresh clone has no import cache, and an export started before the first import has
# finished can miss resources. Import first when the cache is missing or GSB_IMPORT=1
# (set it after adding or changing assets).
if [ ! -d .godot/imported ] || [ "${GSB_IMPORT:-0}" = "1" ]; then
  echo "=== [$T] godot import"
  "$GODOT_BIN" --headless --path . --import 2>&1 | tee -a "$LOG" | tail -n 10
fi

echo "=== [$T] godot export '$PRESET' -> $OUT"
PT_BUILD_TARGET="$T" "$GODOT_BIN" --headless --path . --export-release "$PRESET" "$OUT" 2>&1 | tee -a "$LOG" | tail -n 25

MISSING=0
for f in "$OUT" "$OUT.pck"; do
  [ -s "$f" ] || { echo "Export did not produce $f" >&2; MISSING=1; }
done
compgen -G "$OUTDIR/data_GoScriptBuild_*" >/dev/null || { echo "Export did not produce $OUTDIR/data_GoScriptBuild_*" >&2; MISSING=1; }
[ "$MISSING" -eq 0 ] || exit 1

"$ROOT/scripts/check-log.sh" "$LOG"

echo "=== [$T] done"
ls -la "$OUTDIR" | tail -n 8
