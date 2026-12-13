#!/usr/bin/env bash
# export_public_mpl.sh — Export an MPL-2.0-only copy of GoScriptBuild
# Strips all proprietary folders and files (EOSConfig.cs, GSB Avatar assets,
# platform services) before exporting.
#
# Usage: ./tools/export_public_mpl.sh [output_dir]
#   output_dir defaults to /tmp/GoScriptBuild_public_mpl

set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUTPUT_DIR="${1:-/tmp/GoScriptBuild_public_mpl}"

# Proprietary paths to strip (relative to repo root)
PROPRIETARY_PATHS=(
  "GoScriptBuild/scripts/goscriptbuild"
  "GoScriptBuild/assets/goscriptbuild"
  "GoScriptBuild/scripts/goscriptbuild/EOSConfig.cs"
  "GoScriptBuild/scripts/networking/EOSWrapper.gd"
  "GoScriptBuild/scripts/networking/EOSNetworkManager.cs"
  "GoScriptBuild/scripts/networking/ServerAnimationLoader.cs"
  "GoScriptBuild/scripts/creator/ui/docks/AnimationBrowserDock.cs"
  "GoScriptBuild/scripts/creator/ui/docks/AnimationClipImporter.cs"
  "GoScriptBuild/scripts/creator/AnimationVerification.cs"
  "GoScriptBuild/scripts/datamodel/DirectAnimationOverlay.cs"
  "GoScriptBuild.Tests/AnimationDataTest.cs"
  "new-branding"
  "docs/branding"
  "docs/templates"
  "PROPRIETARY_NOTICE.md"
  "DEV_CHANGELOG.md"
  "LAST_BUILD_LOG.txt"
  "LAST_GIT_DIFF.txt"
  "LAST_RUNTIME_LOG.txt"
  "PROJECT_TREE.txt"
  "GoScriptBuild/builds"
  "builds"
  "GoScriptBuild/.godot"
  "GoScriptBuild/.mono"
  "GoScriptBuild/res:"
  "res:"
)

echo "Exporting MPL-2.0-only copy from: $REPO_ROOT"
echo "Output directory: $OUTPUT_DIR"

# Remove previous export if it exists
rm -rf "$OUTPUT_DIR"

# Create output directory
mkdir -p "$OUTPUT_DIR"

# Copy everything first, then strip proprietary paths
cp -a "$REPO_ROOT/." "$OUTPUT_DIR/"

# Strip proprietary folders and files
for path in "${PROPRIETARY_PATHS[@]}"; do
  target="$OUTPUT_DIR/$path"
  if [ -e "$target" ]; then
    echo "Removing proprietary: $path"
    rm -rf "$target"
  else
    echo "Skipping (not present): $path"
  fi
done

# Also remove the EOSWrapper.gd.bak backup if present
if [ -f "$OUTPUT_DIR/GoScriptBuild/scripts/networking/EOSWrapper.gd.bak" ]; then
  echo "Removing backup: GoScriptBuild/scripts/networking/EOSWrapper.gd.bak"
  rm -f "$OUTPUT_DIR/GoScriptBuild/scripts/networking/EOSWrapper.gd.bak"
fi

# Remove inspect/Recenter tool files
find "$OUTPUT_DIR" -type f -name "__inspect_*" -delete 2>/dev/null || true
find "$OUTPUT_DIR" -type f -name "Recenter*" -delete 2>/dev/null || true
find "$OUTPUT_DIR" -type f -name "*.old" -delete 2>/dev/null || true

# Remove build artifacts and .git from the export
rm -rf "$OUTPUT_DIR/.git"
rm -rf "$OUTPUT_DIR/builds"
rm -rf "$OUTPUT_DIR/GoScriptBuild/.godot"
rm -rf "$OUTPUT_DIR/GoScriptBuild/.mono"

echo ""
echo "MPL-2.0-only export complete: $OUTPUT_DIR"
echo "Proprietary paths stripped:"
for path in "${PROPRIETARY_PATHS[@]}"; do
  if [ ! -e "$OUTPUT_DIR/$path" ]; then
    echo "  - $path (stripped)"
  fi
done
