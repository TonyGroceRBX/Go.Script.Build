#!/usr/bin/env bash
# usage: .gsb_build_one.sh <TARGET: CREATOR|CLIENT|SERVER> "<preset>" <outfile>
set -uo pipefail
T="$1"; PRESET="$2"; NAME="$3"
# Each app gets its own folder: they all emit data_GoScriptBuild_*/GoScriptBuild.dll and overwrite each other otherwise.
OUTDIR="/home/tony/Dev/Go.Script.Build/builds/linux/$NAME"; OUT="$OUTDIR/GoScriptBuild$NAME"; mkdir -p "$OUTDIR"
cd /home/tony/Dev/Go.Script.Build/GoScriptBuild
rm -rf bin obj
echo "=== [$T] dotnet build"
if [ "$T" = "CLIENT" ]; then DT=""; else DT="-p:PT_BUILD_TARGET=$T"; fi
dotnet build GoScriptBuild.csproj -c ExportRelease $DT -nologo -v q 2>&1 | tail -n 5
echo "=== [$T] godot export '$PRESET' -> $OUT"
PT_BUILD_TARGET=$T godot --headless --path . --export-release "$PRESET" "$OUT" 2>&1 | tail -n 25
echo "=== [$T] done"; ls -la "$(dirname "$OUT")" | tail -n 8
