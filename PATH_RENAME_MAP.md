# PATH / NAME CHANGE MAP (read before running commands)
Old -> new, so commands and scripts don't use stale paths. Append newest first.

| Date | Old | New / Note |
|---|---|---|
| 2026-12-10 | `builds/linux/GoScriptBuild{Creator,Client,Server}` (one shared folder) | `builds/linux/{Creator,Client,Server}/GoScriptBuild<App>` |
| 2026-12-10 | `.gsb_build_one.sh <T> <preset> <outfile>` | `.gsb_build_one.sh <T> <preset> <AppFolderName>` |
| 2026-12-10 | `https://api.www.goscriptbuild.com/` | site origin `https://www.goscriptbuild.com/` (BrandConfig.ApiEndpoint) |
| 2026-12-10 | place world upload / `edit` deeplink download | removed: places are server listings; Creator edit deeplink only starts the Creator |
| 2026-12-10 | `scripts/networking/EOSWrapper.gd` (full impl) | stub; full copy at /home/tony/Dev/EOSWrapper.gd.full-backup |
| 2026-12-10 | `creator/ui/docks/Web{Account,Toolbox,Publish}Dock.cs` always compiled | excluded unless `-p:GSB_WEB_DOCKS=TRUE` |
| 2026-12-10 | gsb-web `public/templates/gsb_{shirt,pants}_template.png` | also `*_outline_only.png`; copies in `docs/templates/` |
