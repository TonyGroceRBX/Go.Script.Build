# STRUCTURE MAP (read before running commands)
Where things live and how they connect. Update when structure changes.

## Repos
- Engine: /home/tony/Dev/Go.Script.Build (this repo). Website: /home/tony/Dev/gsb-web (Cloudflare Pages + D1 + R2, project `goscriptbuild-web`).
- Deploy web: `cd /home/tony/Dev/gsb-web && bun run build && npx wrangler pages deploy dist --project-name goscriptbuild-web --commit-dirty=true`.

## Site <-> engine contract
- Engine base URL: `BrandConfig.ApiEndpoint` = site origin. Engine calls `/v1/...` handled by `gsb-web/functions/v1/**` (users/:id, users/:id/avatar, assets/serve/:id/*, game/server/validate, guilds/:id, guilds/:id/member/:userId).
- Engine calls `/api/...` handled by `gsb-web/functions/api/**` (guilds list/create, guilds/:id detail/patch, guilds/:id/members actions, guilds/:id/roles, guilds/:id/wall, places/:id/heartbeat).
- Numeric engine user id = `users.uid` (D1, starts at 1001). Site string id stays internal.
- Avatar JSON: `{colors, assets:[{id,type,accessoryType,name}], isDefault}`; clothing uses `accessoryType` before legacy name hints. Face uses mesh UVs. The official icon source is `GoScriptBuild/assets/goscriptbuild/brand/logo.svg`.
- Toolbox: `/api/library?page=&type=&search=&mine=1` (mine requires Bearer); `/v1/assets/serve/:id/:kind` resolves images, mesh and audio to `/api/assets/:id`. Packed models use `/v1/models/get-model?id=`.
- Upload types are engine-native: `model` takes only `.gsbpacked`, `mesh` takes `.glb/.gltf/.obj`, `script` takes `.luau/.lua` (checked with `obscenity` and capped at 200k characters), `hat` takes meshes plus `.gsbpacked`.
- Assets: `/api/assets/:id` (gzip). Engine caches decoded bytes at `user://asset_cache/<ResourceType>_<id>` and uses cache first.
- Worlds: Publish Project in the Creator sends the packed world to `POST /api/creator/worlds` (creator-authenticated, verified email + authenticator, 32 MB compressed cap). The site stores it in R2 (`worlds/<placeId>/<sha16>.gsbpacked`) and writes `places.r2_key`, `sha256_hash`, `compressed_bytes`, `updated_at`. `GET /v1/worlds/:id` returns that gzip with `X-World-Version`. `places` rows are still the server listings (server_ip, server_port, thumb_key, plus heartbeat fields: last_heartbeat_at, server_name, map_name, game_mode, server_version, region, players_peak, started_at). Join: site `POST /api/places/:id/join` -> deeplink `goscriptbuild://join/<id>?token=&address=&port=`.
- Server heartbeat: C# `NetworkService.ServerSendHeartbeat()` sends to `/api/places/{placeId}/heartbeat` (creator-authenticated, includes active_players, max_players, server_name, map_name, game_mode, etc.) every 10s; place shows online/offline on site based on 5-min heartbeat TTL.
- Login: website account only. Token saved in `user://site_account.cfg` (SiteAccount.cs); servers validate via `/v1/game/server/validate`.

## Engine layout (GoScriptBuild/scripts)
- client/ (ClientEntry, webapi/SiteAccount, webapi/GSBSiteServerInterface), creator/ (CreatorEntry, ui/docks), datamodel/ (GoScriptBuildModel avatar+clothing, services/NetworkService auth + place heartbeat), providers/asset_loaders (GSBAssetProvider), shared/ (BrandConfig, Globals), utils/ (PolyAPI with guild helpers: CreateGuild, GuildMemberAction, GetGuildRoles, CreateOrUpdateGuildRole, DeleteGuildRole, GetGuildWallPosts, CreateGuildWallPost, DeleteGuildWallPost, SendPlaceHeartbeat, GetPlaceStatus).
- Build flags (GoScriptBuild.csproj): CREATOR via `PT_BUILD_TARGET=CREATOR`; ALLOW_SELFHOST on by default; GSB_WEB_DOCKS off by default.

## Build/export
- `./.gsb_build_one.sh <CREATOR|CLIENT|SERVER> "<Creator Linux|Client Linux|Server Linux>" <Creator|Client|Server>` -> builds/linux/<App>/. Always wrap: `timeout -k 5 150s ...`. Never stage in /tmp.
- Never share one output folder between apps (same GoScriptBuild.dll gets overwritten).

## Known gaps
Animation Editor dock unverified/buggy; Creator login-token HTTP error at startup; EOS stubbed; Windows/macOS not built; default free hat/shirt/pants not done. Guilds + server-stats now wired (C# helpers + site endpoints).
