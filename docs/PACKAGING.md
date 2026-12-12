# GoScriptBuild Release Packaging

Cross-platform release packaging for GoScriptBuild Godot 4.7 .NET builds.

## One-time Xubuntu prerequisites (Linux AppImage packaging only)

Install these once on the build machine:

```bash
sudo apt-get update
sudo apt-get install -y p7zip-full
# appimagetool (Linux AppImages):
#   curl -L https://github.com/AppImage/AppImageKit/releases/download/continuous/appimagetool-x86_64.AppImage \
#     -o /usr/local/bin/appimagetool && chmod +x /usr/local/bin/appimagetool
```

Windows (`Setup.exe` via Wine + Inno Setup 6) and macOS (`.dmg` via genisoimage/xorriso) installers are not built on this machine; they must be built natively on Windows and macOS.

## How to run

Exports must already exist under `builds/<platform>/<App>` (e.g. `builds/linux/Client`), produced by `.gsb_build_one.sh`:

```bash
./scripts/package-installers.sh
# or explicitly:
./scripts/package-installers.sh --linux
```

On this Linux build machine only Linux AppImage packaging runs. `--windows` and
`--macos` are accepted but print a skip notice: Windows (`Setup.exe` via
Wine + Inno Setup 6) and macOS (`.dmg` via genisoimage/xorriso) installers
must be built natively on Windows and macOS respectively.

Any target whose `builds/<platform>/<App>` folder does not exist is skipped without failing.

## Native per-OS installers

Windows and macOS installers are produced by running the packaging script on
the respective native OS once the raw exports exist under `builds/windows/<App>`
and `builds/macos/<App>`. Old cross-built Windows/macOS artifacts (produced on
Linux via Wine/Inno Setup and genisoimage/xorriso) are not valid and will be
deleted from the GitHub release; replace them with the native builds.

## Output

All finished release files are written to `builds/releases/` and a summary table of artifact paths and sizes is printed at the end.

## Files

- `scripts/package-installers.sh` — the packaging script (make executable: `chmod +x`)
- `scripts/windows_installer.iss` — parameterized Inno Setup 6 template (`/DAppName`, `/DAppExe`, `/DSourceDir`, `/DOutputBase`)

## Notes

- Installer-only releases: GitHub releases ship installers (`.AppImage`/`.dmg`/`Setup.exe` or fallbacks), not raw exports.
- Portable raw exports remain in `builds/linux/<App>/` for local testing.
