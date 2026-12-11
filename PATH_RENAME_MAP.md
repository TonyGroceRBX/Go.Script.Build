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
| 2026-12-11 | Site guild API only list/create/detail | added members, roles, requests, wall, invites, audit sub-endpoints under `gsb-web/functions/api/guilds/[id]/` |
| 2026-12-11 | `places` table: server_ip/server_port/thumb_key only | added heartbeat fields: last_heartbeat_at, server_name, map_name, game_mode, server_version, region, players_peak, started_at (migration 0015) |
| 2026-12-11 | C# `API.cs` guild structs: APIGuildCreator, APIGuildInfo only | added APIGuildMember, APIGuildRole, APIGuildRelation, APIGuildWallPost, APIGuildCreateRequest/Response, APIGuildUpdateRequest, APIGuildMemberActionRequest/Response, APIGuildRoleRequest/Response, APIGuildWallPostRequest/Response, APIPlaceHeartbeatRequest/Response, APIPlaceStatusResponse |
| 2026-12-11 | C# `PolyAPI.cs`: GetGuildFromID only | added CreateGuild, GuildMemberAction, GetGuildRoles, CreateOrUpdateGuildRole, DeleteGuildRole, GetGuildWallPosts, CreateGuildWallPost, DeleteGuildWallPost, SendPlaceHeartbeat, GetPlaceStatus |
| 2026-12-11 | C# `NetworkService.cs`: heartbeat to /v1/servers/heartbeat only | added PlaceId property + SendPlaceHeartbeat to /api/places/{placeId}/heartbeat every 10s |
