# PATH / NAME CHANGE MAP (read before running commands)
Old -> new, so commands and scripts don't use stale paths. Append newest first.

| Date | Old | New / Note |
|---|---|---|
| 2026-12-15 | Server services sent `GoScriptBuildServerAPI.AuthToken` (never set) as a raw Authorization header | `GameServerCredentials.Apply` (owner session + `X-GSB-Place`, or machine key + `X-GSB-Server`); in-game purchases are paid by the player's Client via `/api/catalog/buy` |
| 2026-12-15 | Join `token` | `ticket` in listed and hosted joins; POST `{ticket,placeID}` for validation. Requires matching website handlers and `0039_join_tickets.sql`. |
| 2026-12-14 | `STRUCTURE_MAP.md` "Known gaps" (one unranked line) | `docs/internal/KNOWN_ISSUES.md`, ranked by severity; private, removed from the public export |
| 2026-12-14 | Website deploy command in `STRUCTURE_MAP.md` | `docs/DEPLOY-WEBSITE.md` (user only) |
| 2026-12-14 | `DEV_CHANGELOG.md` (every change logged, newest first) | frozen at `docs/history/DEV_CHANGELOG-2026.md`; changes are recorded in commit messages (AGENTS.md section 9) |
| 2026-12-14 | `.kilocoderules` (root) + `GoScriptBuild/.kilocoderules` (two conflicting rule sets) | `AGENTS.md` only; `.kilocoderules` and `CLAUDE.md` point to it; nested file removed |
| 2026-12-14 | `LAST_*.txt`, `PROJECT_TREE.txt`, `LAST_GIT_DIFF.txt` committed at the repo root | `logs/` (gitignored; CI uploads it); no tree or git-diff dumps |
| 2026-12-14 | `/tmp/opencode/KILO_HANDOFF.md`, `/tmp/opencode/KILO_STATUS.md` | `.agent/HANDOFF.md`, `.agent/STATUS.md` (gitignored) |
| 2026-12-14 | manual self-verification loop (build, launch, `rg error`, screenshot) | `scripts/verify.sh [--full]` |
| 2026-12-14 | `tools/export_public_mpl.sh` copied the working tree to `/tmp/GoScriptBuild_public_mpl` | exports `git archive HEAD` to `../.gsb_stage/GoScriptBuild_public_mpl` and fails on credential leaks |
| 2026-12-14 | `UploadWorld` wrote `user://exports/place.gsbpacked` only | `POST /api/creator/worlds` (R2 + `places.r2_key`); read back with `GET /v1/worlds/:id` |
| 2026-12-14 | Create page one dropdown, `model` took `.glb/.gltf/.obj` | type tabs; `model` = `.gsbpacked` only, `mesh` = `.glb/.gltf/.obj`, new `script` = `.luau/.lua` (10 GSB Bucks) |
| 2026-12-14 | face PNG sampled with the GLB head UVs | flat front projection (`face_planar` in `limb.gdshader` / `CharacterPreview`), head attachment scale 1, accessory size 1, mesh offset 0 |
| 2026-12-14 | `v1/assets/serve-mesh/:id`, `serve-audio/:id` | `/v1/assets/serve/:id/mesh` and `/v1/assets/serve/:id/audio`; bundled logo source `GoScriptBuild/assets/goscriptbuild/brand/logo.svg` mirrors site `public/brand/logo.svg` |
| 2026-12-10 | `builds/linux/GoScriptBuild{Creator,Client,Server}` (one shared folder) | `builds/linux/{Creator,Client,Server}/GoScriptBuild<App>` |
| 2026-12-10 | `.gsb_build_one.sh <T> <preset> <outfile>` | `.gsb_build_one.sh <T> <preset> <AppFolderName>` |
| 2026-12-10 | `https://api.www.goscriptbuild.com/` | site origin `https://www.goscriptbuild.com/` (BrandConfig.ApiEndpoint) |
| 2026-12-10 | place world upload / `edit` deeplink download | removed: places are server listings; Creator edit deeplink only starts the Creator |
| 2026-12-10 | `scripts/networking/EOSWrapper.gd` (full impl) | stub; full copy kept outside the repo (`EOSWrapper.gd.full-backup` in the workspace root) |
| 2026-12-17 | `scripts/networking/EOSWrapper.gd`, `EOSNetworkManager.cs`, `scripts/goscriptbuild/EOSConfig.cs`, `addons/epic-online-services-godot/` | removed (EOS dropped; hosted servers listen on `GSB_SERVER_PORT`) |
| 2026-12-10 | `creator/ui/docks/Web{Account,Toolbox,Publish}Dock.cs` always compiled | excluded unless `-p:GSB_WEB_DOCKS=TRUE` |
| 2026-12-10 | gsb-web `public/templates/gsb_{shirt,pants}_template.png` | also `*_outline_only.png`; copies in `docs/templates/` |
| 2026-12-11 | Site guild API only list/create/detail | added members, roles, requests, wall, invites, audit sub-endpoints under `gsb-web/functions/api/guilds/[id]/` |
| 2026-12-11 | `places` table: server_ip/server_port/thumb_key only | added heartbeat fields: last_heartbeat_at, server_name, map_name, game_mode, server_version, region, players_peak, started_at (migration 0015) |
| 2026-12-11 | C# `API.cs` guild structs: APIGuildCreator, APIGuildInfo only | added APIGuildMember, APIGuildRole, APIGuildRelation, APIGuildWallPost, APIGuildCreateRequest/Response, APIGuildUpdateRequest, APIGuildMemberActionRequest/Response, APIGuildRoleRequest/Response, APIGuildWallPostRequest/Response, APIPlaceHeartbeatRequest/Response, APIPlaceStatusResponse |
| 2026-12-11 | C# `PolyAPI.cs`: GetGuildFromID only | added CreateGuild, GuildMemberAction, GetGuildRoles, CreateOrUpdateGuildRole, DeleteGuildRole, GetGuildWallPosts, CreateGuildWallPost, DeleteGuildWallPost, SendPlaceHeartbeat, GetPlaceStatus |
| 2026-12-11 | C# `NetworkService.cs`: heartbeat to /v1/servers/heartbeat only | added PlaceId property + SendPlaceHeartbeat to /api/places/{placeId}/heartbeat every 10s |
