#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")" && pwd)"
BUILD="$ROOT/builds"
mkdir -p "$BUILD/linux"
cd "$ROOT/GoScriptBuild"

# .kilocoderules: Creator-only build. Never build CLIENT, SERVER, or installers.
PT_BUILD_TARGET=CREATOR godot --headless --export-release "Creator Linux" "$BUILD/linux/GoScriptBuildCreator"

echo "Creator export complete."
