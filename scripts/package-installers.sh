#!/usr/bin/env bash
# package-installers.sh — Release packaging for GoScriptBuild
# Packages exported Godot 4.7 .NET builds (Client, Creator, Server) from builds/
# into Linux AppImages (.tar.gz fallback). Windows (Setup.exe via Wine/Inno
# Setup 6) and macOS (.dmg via genisoimage/xorriso) installers must be built
# natively on Windows and macOS respectively. Outputs all finished release
# files into builds/releases/ and prints a summary table.
#
# Usage:
#   ./scripts/package-installers.sh --linux
#   (default: Linux only)
# Skips any target whose raw export folder in builds/<platform>/<App> does not exist (no failure).
set -uo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
BUILDS_DIR="$REPO_ROOT/builds"
RELEASES_DIR="$BUILDS_DIR/releases"
ISS_TEMPLATE="$REPO_ROOT/scripts/windows_installer.iss"

APPIMAGETOOL="${APPIMAGETOOL:-appimagetool}"
[ -x "$HOME/.local/bin/appimagetool" ] && APPIMAGETOOL="$HOME/.local/bin/appimagetool"
GENISOIMAGE="${GENISOIMAGE:-genisoimage}"
XORRISO="${XORRISO:-xorriso}"
WINE="${WINE:-wine}"
ISCC_EXE="$HOME/.wine/drive_c/Program Files (x86)/Inno Setup 6/ISCC.exe"

BRAND_ICON="$REPO_ROOT/new-branding/icon.png"

APP_NAME="Go.Script.Build"
PUBLISHER="Tony Groce"
WEBSITE="https://goscriptbuild.com/"

have() { command -v "$1" >/dev/null 2>&1; }

size_human() {
  local f="$1"
  [ -f "$f" ] || { echo "0 B"; return; }
  numfmt --to=iec --suffix=B "$(stat -c '%s' "$f")" 2>/dev/null || stat -c '%s bytes' "$f"
}

SUMMARY_ROWS=()
summary_add() { SUMMARY_ROWS+=("$1|$2|$3"); }

print_summary() {
  if [ "${#SUMMARY_ROWS[@]}" -eq 0 ]; then
    echo "No release artifacts were generated."
    return
  fi
  echo
  echo "============================================================"
  echo " GoScriptBuild — Release Packaging Summary"
  echo "============================================================"
  printf '%-34s | %-24s | %s\n' "Artifact" "Platform" "Size"
  printf '%-34s | %-24s | %s\n' "----------------------------------" "------------------------" "-------------------"
  for row in "${SUMMARY_ROWS[@]}"; do
    IFS='|' read -r name platform size <<< "$row"
    printf '%-34s | %-24s | %s\n' "$name" "$platform" "$size"
  done
  echo "============================================================"
  echo "All release files are in: $RELEASES_DIR"
  echo
}

# Platform -> builds subdir
platform_dir() { echo "$BUILDS_DIR/$1"; }
# App exe / pck names
exe_name()   { echo "GoScriptBuild$1"; }
pck_name()   { echo "GoScriptBuild$1.pck"; }
data_dir()   { echo "data_GoScriptBuild_${1}_x86_64"; }   # linuxbsd -> linux

# ---- Linux: AppImage ----
build_linux() {
  local app="$1"
  local src="$(platform_dir linux)/$app"
  local exe="$(exe_name $app).exe"
  local pck="$(pck_name $app)"

  [ -d "$src" ] || { echo "[linux/$app] skip: $src not found"; return 0; }
  [ -f "$src/$exe" ] || { echo "[linux/$app] skip: $exe not found"; return 0; }
  [ -f "$src/$pck" ] || { echo "[linux/$app] skip: $pck not found"; return 0; }

  echo "[linux/$app] building AppImage..."

  local appdir="$RELEASES_DIR/${app}-AppDir"
  rm -rf "$appdir"
  mkdir -p "$appdir/usr/bin" "$appdir/usr/share/applications" "$appdir/usr/share/icons/hicolor/256x256/apps"

  local datadir="data_GoScriptBuild_linuxbsd_x86_64"
  # Copy the whole export: the exe, the pck, the .NET data folder, the native
  # libraries (.so) and the helper tools (luau-lsp, stylua). A partial copy
  # breaks the Luau language server inside the AppImage.
  cp -a "$src"/. "$appdir/usr/bin/"
  for tool in "$exe" luau-lsp stylua; do
    [ -f "$appdir/usr/bin/$tool" ] && chmod +x "$appdir/usr/bin/$tool"
  done

  cat > "$appdir/AppRun" <<APPRUN
#!/usr/bin/env bash
SELF=\$(readlink -f "\$0")
HERE=\$(dirname "\$SELF")
export LD_LIBRARY_PATH="\$HERE/usr/bin:\$HERE/usr/bin/$datadir:\${LD_LIBRARY_PATH:-}"
exec "\$HERE/usr/bin/$exe" "\$@"
APPRUN
  chmod +x "$appdir/AppRun"

  cat > "$appdir/$app.desktop" <<DESKTOP
[Desktop Entry]
Name=$APP_NAME $app
Exec=$exe
Icon=$app
Type=Application
Categories=Game;
Comment=GoScriptBuild $app — Build, script & play worlds
DESKTOP

  [ -f "$BRAND_ICON" ] && cp "$BRAND_ICON" "$appdir/usr/share/icons/hicolor/256x256/apps/$app.png"

  local out="$RELEASES_DIR/GSB-${app}-linux-x86_64.AppImage"
  if have "$APPIMAGETOOL"; then
    ( cd "$appdir" && ARCH=x86_64 "$APPIMAGETOOL" . "$out" >/dev/null 2>&1 )
    if [ -f "$out" ]; then
      chmod +x "$out"
      summary_add "$(basename "$out")" "Linux (AppImage)" "$(size_human "$out")"
      echo "[linux/$app] done: $out"
    else
      echo "[linux/$app] appimagetool failed, falling back to .tar.gz"
      tar -czf "$RELEASES_DIR/GSB-${app}-linux-x86_64.tar.gz" -C "$RELEASES_DIR" "${app}-AppDir" 2>/dev/null
      [ -f "$RELEASES_DIR/GSB-${app}-linux-x86_64.tar.gz" ] && summary_add "GSB-${app}-linux-x86_64.tar.gz" "Linux (tar.gz)" "$(size_human "$RELEASES_DIR/GSB-${app}-linux-x86_64.tar.gz")"
    fi
  else
    echo "[linux/$app] appimagetool not installed, falling back to .tar.gz"
    tar -czf "$RELEASES_DIR/GSB-${app}-linux-x86_64.tar.gz" -C "$RELEASES_DIR" "${app}-AppDir" 2>/dev/null
    [ -f "$RELEASES_DIR/GSB-${app}-linux-x86_64.tar.gz" ] && summary_add "GSB-${app}-linux-x86_64.tar.gz" "Linux (tar.gz)" "$(size_human "$RELEASES_DIR/GSB-${app}-linux-x86_64.tar.gz")"
  fi
  rm -rf "$appdir"
}

# ---- Windows: Setup.exe via Inno Setup 6 ----
build_windows() {
  local app="$1"
  local src="$(platform_dir windows)/$app"
  local exe="$(exe_name $app).exe"

  [ -d "$src" ] || { echo "[windows/$app] skip: $src not found"; return 0; }
  [ -f "$src/$exe" ] || { echo "[windows/$app] skip: $exe not found"; return 0; }

  echo "[windows/$app] building Setup.exe..."

  local outbase="$RELEASES_DIR/GSB-${app}-windows"
  if have "$WINE" && [ -f "$ISCC_EXE" ]; then
    "$WINE" "$ISCC_EXE" \
      /DAppName="$APP_NAME $app" \
      /DAppExe="$exe" \
      /DSourceDir="$(cd "$src" && pwd -W 2>/dev/null || echo "$src")" \
      /DOutputBase="$(cd "$RELEASES_DIR" && pwd -W 2>/dev/null || echo "$RELEASES_DIR")/GSB-${app}-windows" \
      "$ISS_TEMPLATE" >/dev/null 2>&1
    local setup_exe="$outbase-windows Setup.exe"
    if [ -f "$setup_exe" ]; then
      summary_add "$(basename "$setup_exe")" "Windows (Setup.exe)" "$(size_human "$setup_exe")"
      echo "[windows/$app] done: $setup_exe"
    else
      echo "[windows/$app] Inno Setup produced no Setup.exe, falling back to .zip"
      build_windows_zip "$app" "$src"
    fi
  else
    echo "[windows/$app] Wine/Inno Setup 6 not installed, falling back to .zip"
    build_windows_zip "$app" "$src"
  fi
}

build_windows_zip() {
  local app="$1" src="$2"
  local exe="$(exe_name $app).exe"
  local out="$RELEASES_DIR/GSB-${app}-windows-x64.zip"
  rm -f "$out"
  ( cd "$src" && zip -r "$out" "$exe" "$exe.pck" "$(ls -d data_* 2>/dev/null | head -1)" >/dev/null 2>&1 )
  if [ -f "$out" ]; then
    summary_add "$(basename "$out")" "Windows (zip)" "$(size_human "$out")"
    echo "[windows/$app] done: $out"
  fi
}

# ---- macOS: .dmg ----
build_macos() {
  local app="$1"
  local src="$(platform_dir macos)/$app"
  local exe="$(exe_name $app).exe"

  [ -d "$src" ] || { echo "[macos/$app] skip: $src not found"; return 0; }
  [ -f "$src/$exe" ] || { echo "[macos/$app] skip: $exe not found"; return 0; }

  echo "[macos/$app] building .dmg..."

  local out="$RELEASES_DIR/GSB-${app}-macos.dmg"
  local stagedir="$RELEASES_DIR/${app}-dmg-stage"
  rm -rf "$stagedir"
  mkdir -p "$stagedir"

  local appbundle="$stagedir/$APP_NAME $app.app"
  mkdir -p "$appbundle/Contents/MacOS" "$appbundle/Contents/Resources"
  cp "$src/$exe" "$appbundle/Contents/MacOS/$exe"
  chmod +x "$appbundle/Contents/MacOS/$exe"
  cp "$src/$(pck_name $app)" "$appbundle/Contents/MacOS/$(pck_name $app)"
  [ -d "$src/data_GoScriptBuild_${app}_x86_64" ] && cp -a "$src/data_GoScriptBuild_${app}_x86_64" "$appbundle/Contents/MacOS/"

  cat > "$appbundle/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
	<key>CFBundleName</key><string>$APP_NAME $app</string>
	<key>CFBundleExecutable</key><string>$exe</string>
	<key>CFBundleIdentifier</key><string>com.goscriptbuild.$app</string>
	<key>CFBundleVersion</key><string>1.0.0</string>
	<key>CFBundleShortVersionString</key><string>1.0.0</string>
	<key>LSUIElement</key><false/>
</dict>
</plist>
PLIST

  [ -f "$BRAND_ICON" ] && cp "$BRAND_ICON" "$appbundle/Contents/Resources/icon.png"
  ln -sf /Applications "$stagedir/Applications"

  if have "$GENISOIMAGE" || have "$XORRISO"; then
    if have "$GENISOIMAGE"; then
      "$GENISOIMAGE" -V "GSB $app" -no-pad -r -apple -o "$out" "$stagedir" >/dev/null 2>&1
    else
      "$XORRISO" -as mkisofs -V "GSB $app" -iso-level 3 -o "$out" "$stagedir" >/dev/null 2>&1
    fi
    if [ -f "$out" ]; then
      summary_add "$(basename "$out")" "macOS (.dmg)" "$(size_human "$out")"
      echo "[macos/$app] done: $out"
    else
      echo "[macos/$app] image build failed, falling back to .tar.gz"
      tar -czf "$RELEASES_DIR/GSB-${app}-macos.tar.gz" -C "$RELEASES_DIR" "${app}-dmg-stage" 2>/dev/null
      [ -f "$RELEASES_DIR/GSB-${app}-macos.tar.gz" ] && summary_add "GSB-${app}-macos.tar.gz" "macOS (tar.gz)" "$(size_human "$RELEASES_DIR/GSB-${app}-macos.tar.gz")"
    fi
  else
    echo "[macos/$app] genisoimage/xorriso not installed, falling back to .tar.gz"
    tar -czf "$RELEASES_DIR/GSB-${app}-macos.tar.gz" -C "$RELEASES_DIR" "${app}-dmg-stage" 2>/dev/null
    [ -f "$RELEASES_DIR/GSB-${app}-macos.tar.gz" ] && summary_add "GSB-${app}-macos.tar.gz" "macOS (tar.gz)" "$(size_human "$RELEASES_DIR/GSB-${app}-macos.tar.gz")"
  fi
  rm -rf "$stagedir"
}

# ---- main ----
main() {
  mkdir -p "$RELEASES_DIR"
  local do_linux=0 do_windows=0 do_macos=0
  if [ "$#" -eq 0 ]; then
    do_linux=1
  fi
  for arg in "$@"; do
    case "$arg" in
      --linux)   do_linux=1 ;;
      --windows)
        echo "skip: Windows installers must be built on Windows (native)."
        continue ;;
      --macos)
        echo "skip: macOS installers must be built on macOS (native)."
        continue ;;
      --all)     do_linux=1 ;;
      *) echo "Unknown flag: $arg"; exit 1 ;;
    esac
  done

  echo "==> GoScriptBuild release packaging"
  echo "    Source builds: $BUILDS_DIR"
  echo "    Output dir:    $RELEASES_DIR"
  echo

  local apps=(Client Creator Server)
  for app in "${apps[@]}"; do
    if [ "$do_linux" -eq 1 ]; then build_linux "$app"; fi
    if [ "$do_windows" -eq 1 ]; then build_windows "$app"; fi
    if [ "$do_macos" -eq 1 ]; then build_macos "$app"; fi
  done

  print_summary
}

main "$@"
