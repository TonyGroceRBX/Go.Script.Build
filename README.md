<img src="docs/header.svg" width="100%">

# GoScriptBuild

[![License: MPL 2.0](https://img.shields.io/badge/License-MPL_2.0-brightgreen.svg)](https://opensource.org/licenses/MPL-2.0)
[![Godot Engine](https://img.shields.io/badge/Godot-4.7-blue?logo=godot-engine)](https://godotengine.org/)
[![.NET](https://img.shields.io/badge/.NET-10-purple?logo=dotnet)](https://dotnet.microsoft.com/)

GoScriptBuild is a free 3D multiplayer game engine and platform: **build, script and play your own worlds**. The desktop engine (Godot 4.7 Mono, C#/.NET 10, [Luau](https://luau.org/) scripting) works together with [goscriptbuild.com](https://goscriptbuild.com) — your website account drives your in-game avatar, and worlds, clothing and gear are shared between the site and the game.

![Creator](docs/creator.png)

## Download (Linux)

Get the latest release from the [Releases page](https://github.com/TonyGroceRBX/Go.Script.Build/releases). Linux builds are portable AppImages — download, make executable, run. No installer:

- **GSB-Creator** — build and script worlds, import animations, publish to the website, host playtests
- **GSB-Client** — play worlds from website listings or by IP, host your own servers
- **GSB-Server** — dedicated server for your world

Windows and macOS builds are coming soon.

## Accounts and your avatar

- Sign in with your **goscriptbuild.com** account in the Client and Creator. Servers validate your website token — no separate in-game accounts. Guests can still play locally and on LAN without an account.
- Your website outfit follows you into the game: **shirts, pants, faces, hats and body colors** (plus guild badges) are identical on the site and in-engine. The website avatar editor has a live 3D preview of your dressed character.
- Make your own clothing: download the **585×559 paint layers and sewing guides** from the Avatar/Create pages, paint them, and upload. The engine also accepts legacy **1024×1024** atlas clothing. Uploads include shirts, pants, hats, faces, models, sounds and animations.
- On the website you also get the catalog shop (Bucks and sale passes), guilds, forums, trading, leaderboards and Luau documentation. Publishing a world requires a verified email and an authenticator.

## Creating and publishing worlds

In the Creator you place parts and characters, script with Luau (in-editor docs lookup and script templates included), browse/import animations, and use the **Toolbox** to insert website assets — models, meshes, images, sounds, animations, shirts, pants and hats — straight into your world or onto your character.

**File > Publish** sends your packed world to the website. The listing gets a Play button that hands the server address to the Client through a `goscriptbuild://join/` link.

## Hosting a server

Run the **Server** app, or host from the Creator's Play menu / the Client's host window: pick a world, set the name and port (default **UDP 24221**, LAN discovery **UDP 24222**), and click **Start Server**.

- Publish a listing on the website and keep the server running — it heartbeats to the site and players can join from the listing.
- Or share your public IP and port for direct joins. Forward UDP 24221 on your router (and 24222 so LAN discovery shows the server as online).

## Building from source (Linux)

Requirements: **Godot 4.7.2 Mono** and the **.NET 10 SDK**. Build one app at a time — each app has its own assembly folder under `builds/linux/<App>/`:

```bash
timeout -k 5 150s ./.gsb_build_one.sh CREATOR "Creator Linux" Creator
timeout -k 5 150s ./.gsb_build_one.sh CLIENT  "Client Linux"  Client
timeout -k 5 150s ./.gsb_build_one.sh SERVER  "Server Linux"  Server
```

See [`STRUCTURE_MAP.md`](STRUCTURE_MAP.md) for the project layout and the site↔engine API contract.

This repository is the public **MPL-2.0 source export** of the engine: proprietary EOS/platform services and avatar assets are stripped out. The full engine source is maintained in a private repository; the downloadable AppImages above are built from it.

## Community

- Website: [goscriptbuild.com](https://goscriptbuild.com) — play, create, avatar editor, docs
- Discord: [discord.gg/rqd3BjUQ8k](https://discord.gg/rqd3BjUQ8k)
- Matrix: [#goscriptbuild:matrix.org](https://matrix.to/#/#goscriptbuild:matrix.org) (Element or any Matrix client)

## License

Unless otherwise noted:

- Source code is licensed under the Mozilla Public License Version 2.0. Please check [LICENSE](LICENSE) for more info.
- Brand assets, logos, names, and trademarks are not licensed for reuse.
- Third-party assets and native binaries are governed by their own licenses.

## Contributors

<a href="https://github.com/TonyGroceRBX/Go.Script.Build/graphs/contributors">
  <img src="https://contrib.rocks/image?repo=TonyGroceRBX/Go.Script.Build" />
</a>

Made with [contrib.rocks](https://contrib.rocks).
