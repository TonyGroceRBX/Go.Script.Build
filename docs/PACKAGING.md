# GoScriptBuild Release Packaging

Cross-platform release packaging for GoScriptBuild Godot 4.7 .NET builds.

## One-time Xubuntu prerequisites

Install these once on the build machine:

```bash
sudo apt-get update
sudo apt-get install -y wine genisoimage xorriso p7zip-full
# Inno Setup 6 (Windows installers):
# Download is-6.x.exe from https://jrsoftware.org/isinfo.php and install under Wine:
#   wine is-6.exe /silent
# This places ISCC.exe at $HOME/.wine/drive_c/Program Files (x86)/Inno Setup 6/ISCC.exe
# appimagetool (Linux AppImages):
#   curl -L https://github.com/AppImage/AppImageKit/releases/download/continuous/appimagetool-x86_64.AppImage \
#     -o /usr/local/bin/appimagetool && chmod +x /usr/local/bin/appimagetool
```

## How to run

Exports must already exist under `builds/<platform>/<App>` (e.g. `builds/linux/Client`), produced by `.gsb_build_one.sh`:

```bash
./scripts/package-installers.sh --all
```

Flags:
- `--linux` — AppImage (`.tar.gz` fallback if `appimagetool` missing)
- `--windows` — `Setup.exe` via Wine + Inno Setup 6 (`.zip` fallback if missing)
- `--macos` — `.dmg` via `genisoimage`/`xorriso` (`.tar.gz` fallback if missing)
- `--all` — all three platforms

Any target whose `builds/<platform>/<App>` folder does not exist is skipped without failing.

## Output

All finished release files are written to `builds/releases/` and a summary table of artifact paths and sizes is printed at the end.

## Files

- `scripts/package-installers.sh` — the packaging script (make executable: `chmod +x`)
- `scripts/windows_installer.iss` — parameterized Inno Setup 6 template (`/DAppName`, `/DAppExe`, `/DSourceDir`, `/DOutputBase`)

## Notes

- Installer-only releases: GitHub releases ship installers (`.AppImage`/`.dmg`/`Setup.exe` or fallbacks), not raw exports.
- Portable raw exports remain in `builds/linux/<App>/` for local testing.
