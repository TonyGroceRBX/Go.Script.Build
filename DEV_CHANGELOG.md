# GoScriptBuild — Developer ChangeLog

Format: `YYYY-MM-DD HH:MM | Change | Files modified | Build commands run | Do Not Break | Verification`

---

## 2026-12-07 08:11 | Creator-only builds + rebrand assets applied | Multiple files (see REBRAND_ASSETS.md) | `./build-all.sh` | Do not remove `LoadOverlay?.Hide()` from `CreateNewSession` finally block — without it, exceptions freeze the UI on a blank grey viewport | Verified: builds exported cleanly, .pck files regenerated

## 2026-12-07 08:23 | Fix: blank grey viewport on project open (Creator) | `scripts/datamodel/creator/CreatorService.cs` | `dotnet publish -c ExportRelease -r linux-x64 --self-contained /p:GSB_LAN_HOST=TRUE` + `./build-all.sh` | Do not remove `Interface.LoadOverlay?.Hide()` from the `finally` block — an exception during `session.Init()` previously left the overlay permanently shown, blocking all mouse input | Verified: Creator opens project with `--proj`, no NRE, Explorer/Properties/LoadOverlay load successfully, `/tmp/creator_err.log` empty

## 2026-12-07 08:23 | Fix: RPC error spam in EOSNetworkManager `_Process` | `scripts/networking/EOSNetworkManager.cs` | `dotnet publish ...` + `./build-all.sh` | Do not remove `[Rpc]` attributes on `ReportVoiceLevel`/`SetPlayerVoiceLevel` — without them Godot logs "Unable to get the RPC configuration" every frame | Verified: RPC configuration errors gone from console output

## 2026-12-07 08:23 | Fix: mic HUD Label blocking mouse input | `scripts/networking/EOSNetworkManager.cs` | `dotnet publish ...` + `./build-all.sh` | Do not remove `MouseFilter = Control.MouseFilterEnum.Ignore` on `_micHud` Label — an invisible HUD control on top of the viewport blocks clicks | Verified: no longer blocks viewport input

## 2026-12-07 08:33 | Fix: NullReferenceException in Tabs.Insert during project open | `scripts/creator/CreatorEntry.cs` | `dotnet publish -c ExportRelease -r linux-x64 --self-contained /p:GSB_LAN_HOST=TRUE` + `./build-all.sh` | Do not open project in `_EnterTree` before `Tabs._Ready()` has run — `Tabs.Singleton` constructor sets the static but `_tabBar` is null until `_Ready`, causing NRE in `Tabs.Insert()` | Verified: project opens with `--proj`, `Tabs.Insert()` succeeds, no error in `/tmp/creator_err.log`

## 2026-12-07 08:39 | Add .kilocoderules (Creator-only build scope) + DEV_CHANGELOG.md | `.kilocoderules`, `GoScriptBuild/.kilocoderules`, `DEV_CHANGELOG.md` | None (rules file only) | Do not add CLIENT/SERVER/INSTALLER to FORBIDDEN_TARGETS removal — Creator-only builds prevent .dll/.pck mismatches | Verified: .kilocoderules copied to both repo root and GoScriptBuild subdir

## 2026-12-07 09:07 | Replace DefaultFace.png + add .gsbanim animation system + Animation Editor Dock | `assets/textures/client/character/DefaultFace.png`, `scripts/datamodel/AnimationData.cs`, `scripts/networking/ServerAnimationLoader.cs`, `scripts/datamodel/Animator.cs`, `scripts/creator/ui/docks/AnimationEditorDock.cs`, `server_animations/` (new dir) | `dotnet publish GoScriptBuild.csproj -c ExportRelease -r linux-x64 --self-contained true -p:PT_BUILD_TARGET=CREATOR -o /home/tony/Dev/Go.Script.Build/builds/linux` + `godot --headless --path /home/tony/Dev/Go.Script.Build/GoScriptBuild --export-release "Creator Linux" /home/tony/Dev/Go.Script.Build/builds/linux/GoScriptBuildCreator.pck` | Do not remove `[Rpc]` attributes on `NetRecvCustomAnimations` — without them Godot logs RPC config errors every frame; do not change `include_filter` in export_presets.cfg to exclude server_animations/ without also updating AnimationEditorDock save path | Verified: dotnet publish succeeded (0 errors); godot export completed successfully (only benign Android settings warning); GoScriptBuildCreator (73 MB) and GoScriptBuildCreator.pck (59 MB) generated; DefaultFace.png is now 512x512 RGBA transparent

---

**Next pending:** None — all fixes applied and verified.
