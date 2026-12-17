#!/usr/bin/env bash
# export_public_mpl.sh — Export an MPL-2.0-only copy of GoScriptBuild
# Strips all proprietary folders and files (EOSConfig.cs, GSB Avatar assets,
# platform services) before exporting.
#
# Usage: ./tools/export_public_mpl.sh [output_dir]
#   output_dir defaults to ../.gsb_stage/GoScriptBuild_public_mpl (next to the repo; /tmp is a small RAM disk)
#
# Exports the committed tree (HEAD) only: untracked and gitignored files such as .env,
# .dev.vars, eos_config.cfg, keys, logs and node_modules never reach the export.
# Reject committed EOS credentials before archiving, then scan the stripped export.

set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUTPUT_DIR="${1:-$REPO_ROOT/../.gsb_stage/GoScriptBuild_public_mpl}"
REVISION=$(git -C "$REPO_ROOT" rev-parse --verify HEAD)
python3 "$REPO_ROOT/tools/check_eos_export.py" "$REPO_ROOT" "$REVISION"

# Proprietary paths to strip (relative to repo root)
PROPRIETARY_PATHS=(
  "GoScriptBuild/scripts/goscriptbuild"
  "GoScriptBuild/assets/goscriptbuild"
  "GoScriptBuild/scripts/goscriptbuild/EOSConfig.cs"
  "GoScriptBuild/scripts/networking"
  "GoScriptBuild/scripts/creator/ui/docks/AnimationBrowserDock.cs"
  "GoScriptBuild/scripts/creator/ui/docks/AnimationClipImporter.cs"
  "GoScriptBuild/scripts/creator/AnimationVerification.cs"
  "GoScriptBuild/scripts/datamodel/DirectAnimationOverlay.cs"
  "GoScriptBuild.Tests/AnimationDataTest.cs"
  "GoScriptBuild.Tests/FootstepSoundsTest.cs"
  "GoScriptBuild.Tests/VoiceTalkIconTest.cs"
  "GoScriptBuild.Tests/LogRedactionTest.cs"
  "GoScriptBuild.Tests/TerrainDataCodecTest.cs"
  "GoScriptBuild.Tests/MaterialVariantsTest.cs"
  "GoScriptBuild.Tests/VersionManagerTest.cs"
  "tools/build_material_variants.py"
  "tools/fetch_ambientcg.py"
  # Terrain3D (MIT, third party) is used only by the proprietary terrain feature, so it is left out too.
  "GoScriptBuild/addons/terrain_3d"
  # Upstream replacement harness: shows which files still come from upstream.
  "tools/upstream_audit.py"
  "docs/upstream-audit"
  "docs/UPSTREAM_REPLACEMENT_PLAN.md"
  "new-branding"
  "docs/branding"
  "docs/templates"
  # GoScriptBuild-written features and tools (not from upstream): kept private.
  "GoScriptBuild/scripts/client/ui/core/console/tabs/CommandBarTab.cs"
  "GoScriptBuild/scripts/creator/ui/docks/bottombar/CommandBarTab.cs"
  "GoScriptBuild/scripts/client/webapi/GameServerCredentials.cs"
  "GoScriptBuild/scripts/utils/MultipartForm.cs"
  "GoScriptBuild/scripts/utils/PublicAddress.cs"
  "GoScriptBuild.Tests/GameServerWebTest.cs"
  "GoScriptBuild.Tests/MultipartFormTest.cs"
  "GoScriptBuild.Tests/PublicAddressTest.cs"
  "GoScriptBuild.Tests/SiteSessionTest.cs"
  "GoScriptBuild/assets/textures/parts"
  "GoScriptBuild/assets/textures/creator/ribbon/terrain.svg"
  "GoScriptBuild/assets/textures/creator/ribbon/terrain.svg.import"
  "GoScriptBuild/assets/textures/datamodel/Terrain.svg"
  "GoScriptBuild/assets/textures/datamodel/Terrain.svg.import"
  "tools/world_builder"
  "war_ww2_project"
  "packaging"
  "fly.toml"
  "Dockerfile"
  ".dockerignore"
  "docs/DEPLOY-WEBSITE.md"
  "scripts/setup-linux.sh"
  "CLAUDE.md"
  # Agent rules name internal security notes; release packaging notes describe private scripts.
  "AGENTS.md"
  "docs/PACKAGING.md"
  "scripts/package-installers.sh"
  # CI is written for the private repo (it builds stripped code); the public repo has none.
  ".github/workflows"
  "PROPRIETARY_NOTICE.md"
  "DEV_CHANGELOG.md"
  "docs/history"
  "docs/internal"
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

# Copy the committed tree first, then strip proprietary paths.
# git archive leaves out untracked and gitignored files (secrets, logs, build output).
if [ -n "$(git -C "$REPO_ROOT" status --porcelain)" ]; then
  echo "WARNING: uncommitted changes are NOT exported; this exports HEAD ($(git -C "$REPO_ROOT" rev-parse --short HEAD))." >&2
fi
git -C "$REPO_ROOT" archive --format=tar "$REVISION" | tar -x -C "$OUTPUT_DIR"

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

# Agent and build logs (gitignored now, but older commits still carry some)
find "$OUTPUT_DIR" -maxdepth 1 -type f \( -name "LAST_*.txt" -o -name "APPIMAGE_LOG.txt" \) -delete
rm -rf "$OUTPUT_DIR/logs"

# Remove inspect/Recenter tool files
find "$OUTPUT_DIR" -type f -name "__inspect_*" -delete 2>/dev/null || true
find "$OUTPUT_DIR" -type f -name "Recenter*" -delete 2>/dev/null || true
find "$OUTPUT_DIR" -type f -name "*.old" -delete 2>/dev/null || true

# Remove build artifacts and .git from the export
rm -rf "$OUTPUT_DIR/.git"
rm -rf "$OUTPUT_DIR/builds"
rm -rf "$OUTPUT_DIR/GoScriptBuild/.godot"
rm -rf "$OUTPUT_DIR/GoScriptBuild/.mono"

# Leak check 0: private documents (docs/internal/ holds the known security issues) must be gone,
# wherever a move or copy put them.
INTERNAL_LEFT="$(find "$OUTPUT_DIR" \( -path "$OUTPUT_DIR/docs/internal" -o -name KNOWN_ISSUES.md \) -print -quit)"
if [ -n "$INTERNAL_LEFT" ]; then
  echo "LEAK: a private document is in the export: ${INTERNAL_LEFT#"$OUTPUT_DIR"/}. Do not publish $OUTPUT_DIR." >&2
  exit 1
fi
echo "Leak check: no private documents in the export."

# Leak check 1: compare optional local credentials without exposing them in argv.
python3 "$REPO_ROOT/tools/check_eos_export.py" "$REPO_ROOT" "$REVISION" "$OUTPUT_DIR"

# Leak check 2: gitleaks with its default rules and only public-identifier exceptions
# (tools/public-export.gitleaks.toml), none of the private repo's.
if command -v gitleaks >/dev/null; then
  if ! gitleaks dir "$OUTPUT_DIR" --config "$REPO_ROOT/tools/public-export.gitleaks.toml" --redact --no-banner; then
    echo "LEAK: gitleaks found secrets in the export. Do not publish $OUTPUT_DIR." >&2
    exit 1
  fi
  echo "Leak check: gitleaks found nothing in the export."
else
  echo "LEAK CHECK FAILED: gitleaks is required for a public export." >&2
  exit 1
fi

echo ""
echo "MPL-2.0-only export complete: $OUTPUT_DIR"
echo "Proprietary paths stripped:"
for path in "${PROPRIETARY_PATHS[@]}"; do
  if [ ! -e "$OUTPUT_DIR/$path" ]; then
    echo "  - $path (stripped)"
  fi
done
