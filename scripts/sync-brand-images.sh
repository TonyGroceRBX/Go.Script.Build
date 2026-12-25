#!/usr/bin/env bash
# Makes every app picture with our logo from one file: GoScriptBuild/assets/goscriptbuild/brand/logo.svg,
# the same logo as the website's /brand/logo.svg (public/brand/logo.svg in the website repo).
#
#   ./scripts/sync-brand-images.sh
#
# Rerun it after the logo changes. Needs rsvg-convert and imagemagick.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
G="$ROOT/GoScriptBuild"
LOGO="$G/assets/goscriptbuild/brand/logo.svg"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

cp "$LOGO" "$WORK/logo.svg"
# Android cuts its own shape out of the icon, so there the sign alone is used: in colour, and in white for themed icons.
grep -v '<rect' "$LOGO" > "$WORK/sign.svg"
sed -E 's/stroke="#[0-9A-Fa-f]{6}"/stroke="#FFFFFF"/g' "$WORK/sign.svg" > "$WORK/sign_white.svg"
rsvg-convert -w 512 "$WORK/logo.svg" -o "$WORK/logo_512.png"
rsvg-convert -w 1024 "$WORK/logo.svg" -o "$WORK/logo_1024.png"
cp "$WORK/logo_512.png" "$WORK/icon_512.png"
rsvg-convert -w 400 "$WORK/sign.svg" -o "$WORK/sign.png"
rsvg-convert -w 400 "$WORK/sign_white.svg" -o "$WORK/sign_white.png"
rsvg-convert -w 512 "$WORK/sign_white.svg" -o "$WORK/icon_white_512.png"
convert -size 1920x1080 xc:'#16191E' \( "$WORK/logo_512.png" -resize 256x256 \) -gravity center -composite "$WORK/boot.png"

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
  [ -f "$L/$app/AndroidAdaptiveBackground.png" ] && convert -size 432x432 xc:'#1E222A' "$L/$app/AndroidAdaptiveBackground.png"
  [ -f "$L/$app/AndroidAdaptiveForeground.png" ] && convert "$WORK/sign.png" -background none -gravity center -extent 432x432 "$L/$app/AndroidAdaptiveForeground.png"
  [ -f "$L/$app/AndroidAdaptiveMonochrome.png" ] && convert "$WORK/sign_white.png" -background none -gravity center -extent 432x432 "$L/$app/AndroidAdaptiveMonochrome.png"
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
cp "$WORK/sign_white.svg" "$B/gsb_logo_white.svg"
convert -size 1280x720 xc:'#16191E' \( "$WORK/logo_512.png" -resize 300x300 \) -gravity center -composite "$B/place_thumbnail.png"
rm -f "$B/gsb_logo_color.svg.png"

echo "Brand images made from $LOGO"
