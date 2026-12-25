#!/usr/bin/env bash
# export_public_mpl.sh — Export an MPL-2.0-only copy of GoScriptBuild
# Strips all proprietary folders and files (GSB Avatar assets,
# platform services) before exporting.
#
# Usage: ./tools/export_public_mpl.sh [output_dir]
#   output_dir defaults to ../.gsb_stage/GoScriptBuild_public_mpl (next to the repo; /tmp is a small RAM disk)
#
# Exports the committed tree (HEAD) only: untracked and gitignored files such as .env,
# .dev.vars, keys, logs and node_modules never reach the export. The stripped export is
# scanned for secrets with gitleaks before it may be published.

set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUTPUT_DIR="${1:-$REPO_ROOT/../.gsb_stage/GoScriptBuild_public_mpl}"
REVISION=$(git -C "$REPO_ROOT" rev-parse --verify HEAD)

# Proprietary paths to strip (relative to repo root)
PROPRIETARY_PATHS=(
  "tools/clothes"
  "GoScriptBuild/scripts/goscriptbuild"
  "GoScriptBuild/assets/goscriptbuild"
  "GoScriptBuild/scripts/networking"
  "GoScriptBuild/scripts/creator/ui/docks/AnimationBrowserDock.cs"
  "GoScriptBuild/scripts/creator/ui/docks/AnimationClipImporter.cs"
  "GoScriptBuild/scripts/creator/AnimationVerification.cs"
  "GoScriptBuild/scripts/datamodel/DirectAnimationOverlay.cs"
  "GoScriptBuild.Tests/AnimationDataTest.cs"
  "GoScriptBuild.Tests/FootstepSoundsTest.cs"
  "GoScriptBuild.Tests/VoiceTalkIconTest.cs"
  "GoScriptBuild.Tests/VoiceTest.cs"
  "GoScriptBuild.Tests/PassesTest.cs"
  "GoScriptBuild.Tests/ViewerContentTest.cs"
  "GoScriptBuild.Tests/GameRepoSyncTest.cs"
  "GoScriptBuild.Tests/GameRepoWorkTest.cs"
  "GoScriptBuild.Tests/AvatarGoreTest.cs"
  "GoScriptBuild.Tests/DyingTest.cs"
  "GoScriptBuild.Tests/ContentTagsTest.cs"
  "GoScriptBuild.Tests/TerrainToolsTest.cs"
  "GoScriptBuild.Tests/TerrainShapesTest.cs"
  "GoScriptBuild.Tests/ProjectBundleTest.cs"
  "GoScriptBuild.Tests/ProjectHistoryTest.cs"
  "GoScriptBuild.Tests/InlineScriptFilesTest.cs"
  "GoScriptBuild.Tests/TerrainCombatTest.cs"
  "GoScriptBuild.Tests/TerrainTunnelTest.cs"
  "GoScriptBuild.Tests/PerfReportTest.cs"
  "GoScriptBuild.Tests/LadderReachTest.cs"
  "GoScriptBuild.Tests/RungLadderTest.cs"
  "GoScriptBuild.Tests/GunFeelTest.cs"
  "GoScriptBuild.Tests/ModelFramingTest.cs"
  "GoScriptBuild.Tests/ToolClipsTest.cs"
  "GoScriptBuild.Tests/SendBudgetTest.cs"
  "GoScriptBuild.Tests/ShotReachTest.cs"
  "GoScriptBuild.Tests/TemplateFilesTest.cs"
  "GoScriptBuild.Tests/WaterTest.cs"
  "GoScriptBuild.Tests/WaterPhysicsTest.cs"
  "GoScriptBuild.Tests/VehicleAndBlastTest.cs"
  "GoScriptBuild.Tests/VehicleFeelTest.cs"
  "GoScriptBuild.Tests/TeamCreateTest.cs"
  "GoScriptBuild.Tests/AppFitTest.cs"
  "GoScriptBuild.Tests/KeptTest.cs"
  "GoScriptBuild.Tests/ServerUpdateTest.cs"
  "GoScriptBuild.Tests/ShotViewTest.cs"
  "GoScriptBuild.Tests/SlowStepsTest.cs"
  "GoScriptBuild.Tests/TeamSessionTest.cs"
  "GoScriptBuild.Tests/EmotesTest.cs"
  "GoScriptBuild.Tests/AnimationLayersTest.cs"
  "GoScriptBuild.Tests/AnimDraftTest.cs"
  "GoScriptBuild.Tests/PartAnimationTest.cs"
  "GoScriptBuild.Tests/WeatherTest.cs"
  "GoScriptBuild.Tests/GunTest.cs"
  "GoScriptBuild.Tests/TrunkOnlyTest.cs"
  "GoScriptBuild.Tests/EmoteTest.cs"
  "GoScriptBuild.Tests/TouchLayoutTest.cs"
  "GoScriptBuild.Tests/ScreenshotSharingTest.cs"
  "GoScriptBuild.Tests/StanceAndReloadTest.cs"
  "GoScriptBuild.Tests/OutfitFileTest.cs"
  "GoScriptBuild.Tests/HandFitTest.cs"
  "GoScriptBuild.Tests/VehicleWeaponTest.cs"
  "GoScriptBuild.Tests/MovingPartTest.cs"
  "GoScriptBuild.Tests/GuildToolsTest.cs"
  "GoScriptBuild.Tests/ScriptingHelpersTest.cs"
  "GoScriptBuild.Tests/ServerHostingTest.cs"
  "GoScriptBuild.Tests/TeamServerTest.cs"
  "GoScriptBuild/modules/creator/codehint/luau/gsb_task.d.luau"
  "GoScriptBuild/assets/textures/datamodel/Water.svg"
  "GoScriptBuild/assets/textures/datamodel/TouchButton.svg"
  "GoScriptBuild/assets/textures/datamodel/TouchButton.svg.import"
  "GoScriptBuild/assets/textures/datamodel/MeshPaint.svg"
  "GoScriptBuild/assets/textures/datamodel/MeshPaint.svg.import"
  "GoScriptBuild/assets/textures/datamodel/UIModelView.svg"
  "GoScriptBuild/assets/textures/datamodel/UIModelView.svg.import"
  "GoScriptBuild/assets/textures/datamodel/VehicleSeat.svg"
  "GoScriptBuild/assets/textures/datamodel/VehicleSeat.svg.import"
  "GoScriptBuild/assets/textures/datamodel/VehicleWheel.svg"
  "GoScriptBuild/assets/textures/datamodel/VehicleWheel.svg.import"
  "GoScriptBuild/assets/textures/datamodel/PlaneSeat.svg"
  "GoScriptBuild/assets/textures/datamodel/PlaneSeat.svg.import"
  "GoScriptBuild/assets/textures/datamodel/Vehicle.svg"
  "GoScriptBuild/assets/textures/datamodel/Vehicle.svg.import"
  "GoScriptBuild/assets/textures/datamodel/Boat.svg"
  "GoScriptBuild/assets/textures/datamodel/Boat.svg.import"
  "GoScriptBuild/assets/textures/datamodel/Plane.svg"
  "GoScriptBuild/assets/textures/datamodel/Plane.svg.import"
  "GoScriptBuild/assets/textures/datamodel/Sail.svg"
  "GoScriptBuild/assets/textures/datamodel/Sail.svg.import"
  "GoScriptBuild/assets/textures/datamodel/ArmorZone.svg"
  "GoScriptBuild/assets/textures/datamodel/ArmorZone.svg.import"
  "GoScriptBuild.Tests/LogRedactionTest.cs"
  "GoScriptBuild.Tests/ArmorZoneTest.cs"
  "GoScriptBuild.Tests/TerrainDataCodecTest.cs"
  "GoScriptBuild.Tests/MaterialVariantsTest.cs"
  "GoScriptBuild.Tests/AvatarModelTest.cs"
  "GoScriptBuild.Tests/AvatarMeshCompactTest.cs"
  "GoScriptBuild.Tests/AvatarBodyShapeTest.cs"
  "GoScriptBuild.Tests/AvatarHeadLookTest.cs"
  "GoScriptBuild.Tests/AvatarCoverTest.cs"
  "GoScriptBuild.Tests/AvatarClothMapTest.cs"
  "GoScriptBuild.Tests/AvatarHeadTest.cs"
  "GoScriptBuild.Tests/GsbPaletteTest.cs"
  # Tests of proprietary code that were missing here until 2026-12-20 (they went out with the public copy).
  "GoScriptBuild.Tests/OutfitInfoTest.cs"
  "GoScriptBuild.Tests/ChatSafetyTest.cs"
  "GoScriptBuild.Tests/ReportSenderTest.cs"
  "GoScriptBuild.Tests/VehicleCrewTest.cs"
  "GoScriptBuild.Tests/HeldPartsTest.cs"
  "GoScriptBuild.Tests/NpcPaceTest.cs"
  "GoScriptBuild.Tests/ServerBodiesTest.cs"
  "GoScriptBuild.Tests/SecondPlaytestTest.cs"
  "GoScriptBuild.Tests/MeshPaintTest.cs"
  "GoScriptBuild.Tests/CombatFeelTest.cs"
  "GoScriptBuild.Tests/GuestPolicyTest.cs"
  "GoScriptBuild.Tests/GraphicsAutoTest.cs"
  "GoScriptBuild.Tests/DrawDistanceTest.cs"
  "GoScriptBuild.Tests/TextureShareTest.cs"
  "GoScriptBuild.Tests/BuoyancySearchTest.cs"
  "GoScriptBuild.Tests/LocalTestPackTest.cs"
  "GoScriptBuild.Tests/LocalAssetSendingTest.cs"
  "GoScriptBuild.Tests/WorldLoadScreenTest.cs"
  "GoScriptBuild.Tests/ProjectFileStoreTest.cs"
  "GoScriptBuild.Tests/SignalOnceScaleTest.cs"
  "GoScriptBuild.Tests/WorldAssetsWaitTest.cs"
  "GoScriptBuild.Tests/LocalPackReadTest.cs"
  "GoScriptBuild.Tests/PendingPositionsTest.cs"
  "GoScriptBuild.Tests/OccluderPiecesTest.cs"
  "GoScriptBuild.Tests/PartTransparencyTest.cs"
  "GoScriptBuild.Tests/CharacterGroundingTest.cs"
  "GoScriptBuild.Tests/AIHelperTest.cs"
  "GoScriptBuild.Tests/NetHardeningTest.cs"
  "GoScriptBuild.Tests/FastJoinTest.cs"
  "GoScriptBuild.Tests/NearFirstTest.cs"
  "GoScriptBuild.Tests/SiteScreenTest.cs"
  "GoScriptBuild.Tests/AppUpdateTest.cs"
  "GoScriptBuild.Tests/WifiGamesTest.cs"
  "GoScriptBuild.Tests/PhotoAndHoldTest.cs"
  "GoScriptBuild.Tests/CharactersTest.cs"
  "GoScriptBuild.Tests/GameTestMathTest.cs"
  "GoScriptBuild.Tests/MovementCheckTest.cs"
  "GoScriptBuild/addons/GsbSiteView"
  "tools/android"
  "GoScriptBuild.Tests/SecureLinkTest.cs"
  "tools/gen_ai_guides.py"
  "tools/avatar"
  "GoScriptBuild.Tests/VersionManagerTest.cs"
  "tools/build_material_variants.py"
  "tools/fetch_ambientcg.py"
  "tools/make_flat_terrain_template.py"
  # The Flat Terrain template holds a Terrain, which only the private build has.
  "GoScriptBuild/modules/creator/world-templates/flat-terrain"
  "GoScriptBuild/modules/creator/world-templates/car-test"
  "GoScriptBuild/modules/creator/world-templates/plane-test"
  "GoScriptBuild/modules/creator/world-templates/boat-test"
  "tools/make_vehicle_templates.py"
  "GoScriptBuild/modules/creator/world-templates/clash-ring"
  "GoScriptBuild/modules/creator/world-templates/battle-starter"
  "tools/make_fighting_template.py"
  "GoScriptBuild/modules/creator/world-templates/gate-runner"
  "tools/make_gate_runner_template.py"
  "tools/gate_runner"
  # Terrain3D (MIT, third party) is used only by the proprietary terrain feature, so it is left out too.
  "GoScriptBuild/addons/terrain_3d"
  # Upstream replacement harness: shows which files still come from upstream.
  "tools/upstream_audit.py"
  "tools/make_ui_pictures.py"
  "tools/render_avatar_picture.py"
  "docs/upstream-audit"
  "docs/UPSTREAM_REPLACEMENT_PLAN.md"
  "new-branding"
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
  "GoScriptBuild/assets/textures/datamodel/AnimationClip.svg"
  "GoScriptBuild/assets/textures/datamodel/AnimationClip.svg.import"
  "GoScriptBuild/assets/textures/creator/ribbon/testgame.svg"
  "GoScriptBuild/assets/textures/creator/ribbon/testgame.svg.import"
  "GoScriptBuild/assets/textures/creator/ribbon/animate.svg"
  "GoScriptBuild/assets/textures/creator/ribbon/animate.svg.import"
  "GoScriptBuild/assets/textures/creator/ribbon/ai.svg"
  "GoScriptBuild/assets/textures/creator/ribbon/ai.svg.import"
  "GoScriptBuild/assets/textures/creator/ribbon/union.svg"
  "GoScriptBuild/assets/textures/creator/ribbon/union.svg.import"
  "GoScriptBuild/assets/textures/creator/ribbon/negate.svg"
  "GoScriptBuild/assets/textures/creator/ribbon/negate.svg.import"
  "GoScriptBuild/assets/textures/creator/ribbon/intersect.svg"
  "GoScriptBuild/assets/textures/creator/ribbon/intersect.svg.import"
  "GoScriptBuild/assets/textures/creator/ribbon/separate.svg"
  "GoScriptBuild/assets/textures/creator/ribbon/separate.svg.import"
  "GoScriptBuild/assets/textures/creator/ribbon/teamcreate.svg"
  "GoScriptBuild/assets/textures/creator/ribbon/teamcreate.svg.import"
  "GoScriptBuild/assets/textures/datamodel/Terrain.svg"
  "GoScriptBuild/assets/textures/datamodel/Terrain.svg.import"
  # Unions (Model > Union / Negate / Intersect / Separate).
  "GoScriptBuild/assets/textures/datamodel/Union.svg"
  "GoScriptBuild/assets/textures/datamodel/Union.svg.import"
  "GoScriptBuild.Tests/UnionTest.cs"
  "tools/world_builder"
  "war_ww2_project"
  "games"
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

# Leak check 1: gitleaks with its default rules and only public-identifier exceptions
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
