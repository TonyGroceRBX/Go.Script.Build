#!/usr/bin/env bash
# Replace every app branding image with the art served by the GSB website.
#
#   ./scripts/sync-brand-images.sh
#
# Source of truth: https://goscriptbuild.com/brand/{logo.svg,icon.webp,icon_white.webp,boot_splash.webp}
# Nothing here is drawn locally: the site owns the brand art. Rerun this script
# after a brand change on the website. Needs rsvg-convert and imagemagick.
set -euo pipefail
BASE="https://goscriptbuild.com/brand"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
G="$ROOT/GoScriptBuild"
WORK="$ROOT/.brand_sync"
mkdir -p "$WORK" "$G/assets/textures/logo"
trap 'rm -rf "$WORK"' EXIT

curl -fsS --max-time 30 "$BASE/logo.svg" -o "$WORK/logo.svg"
curl -fsS --max-time 30 "$BASE/icon.webp" -o "$WORK/icon.webp"
curl -fsS --max-time 30 "$BASE/icon_white.webp" -o "$WORK/icon_white.webp"
curl -fsS --max-time 30 "$BASE/boot_splash.webp" -o "$WORK/boot_splash.webp"

# Master renders straight from the site files.
rsvg-convert -w 512 "$WORK/logo.svg" -o "$WORK/logo_512.png"
rsvg-convert -w 1024 "$WORK/logo.svg" -o "$WORK/logo_1024.png"
convert "$WORK/icon.webp" -resize 512x512 -background none -gravity center -extent 512x512 "$WORK/icon_512.png"
convert "$WORK/icon_white.webp" -resize 512x512 -background none -gravity center -extent 512x512 "$WORK/icon_white_512.png"
convert "$WORK/boot_splash.webp" -resize 1920x1080! "$WORK/boot.png"

L="$G/assets/textures/logo"
cp "$WORK/logo_1024.png" "$L/logo.png"
cp "$WORK/logo_1024.png" "$L/logo-text.png"
cp "$WORK/logo_512.png"  "$L/text-only.png"
cp "$WORK/boot.png"      "$L/boot.png"

# Per-platform window icons for every app.
for app in client creator; do
  [ -d "$L/$app" ] || continue
  for f in android linux windows mac; do
    [ -f "$L/$app/$f.png" ] && convert "$WORK/icon_512.png" -resize 256x256 "$L/$app/$f.png"
  done
  [ -f "$L/$app/AndroidAdaptiveBackground.png" ] && convert -size 432x432 xc:'#16191E' "$L/$app/AndroidAdaptiveBackground.png"
  [ -f "$L/$app/AndroidAdaptiveForeground.png" ] && convert "$WORK/icon_512.png" -resize 300x300 -background none -gravity center -extent 432x432 "$L/$app/AndroidAdaptiveForeground.png"
  [ -f "$L/$app/AndroidAdaptiveMonochrome.png" ] && convert "$WORK/icon_white_512.png" -resize 300x300 -background none -gravity center -extent 432x432 "$L/$app/AndroidAdaptiveMonochrome.png"
done

# Shared branding folder used by the menus and splash.
B="$G/assets/goscriptbuild/branding"
mkdir -p "$B"
cp "$WORK/logo_1024.png" "$B/gsb_logo_color.png"
cp "$WORK/logo_512.png"  "$B/gsb_logo_color.svg.png" 2>/dev/null || true
cp "$WORK/icon_512.png"  "$B/icon.png"
cp "$WORK/icon_white_512.png" "$B/gsb_logo_white.png"
cp "$WORK/icon_512.png"  "$B/goscriptbuild.png"
cp "$WORK/logo.svg"      "$B/gsb_banner.svg"
rm -f "$B/gsb_logo_color.svg.png"

echo "Brand images synced from $BASE"
