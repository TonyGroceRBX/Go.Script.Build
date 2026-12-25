<img src="docs/header.svg" width="100%">

# GoScriptBuild

[![License: MPL 2.0](https://img.shields.io/badge/License-MPL_2.0-brightgreen.svg)](https://opensource.org/licenses/MPL-2.0)
[![Godot Engine](https://img.shields.io/badge/Godot-4.7-blue?logo=godot-engine)](https://godotengine.org/)
[![.NET](https://img.shields.io/badge/.NET-10-purple?logo=dotnet)](https://dotnet.microsoft.com/)

GoScriptBuild is a free 3D multiplayer game engine and platform: **build, script and play your own worlds**. The desktop engine (Godot 4.7 Mono, C#/.NET 10, [Luau](https://luau.org/) scripting) works together with [goscriptbuild.com](https://goscriptbuild.com) — your website account drives your in-game avatar, and worlds, clothing and gear are shared between the site and the game.

## Download and install

Get the latest version from the [Releases page](https://github.com/TonyGroceRBX/Go.Script.Build/releases/latest). Every release has three apps for Windows, Linux and macOS, and the Client for Android:

- **Client**: play worlds from the website or a server list, and host your own servers.
- **Creator**: build and script worlds, import animations, publish to the website.
- **Server**: a dedicated server for your world.

### Windows: `GoScriptBuild-<version>-windows-x86_64-setup.exe`

1. Download the setup file and run it. Windows may show "Windows protected your PC" for a new download: click **More info → Run anyway**.
2. Choose to install for yourself (no administrator needed) or for everyone on the computer.
3. Pick the apps you want (Client, Creator, Server) and whether to add desktop shortcuts.
4. Finish. The installer adds these shortcuts and lets the website open GoScriptBuild through `goscriptbuild://` links:

| Shortcut | What it does |
|---|---|
| **GoScriptBuild** | Checks for a new version, installs it, then opens goscriptbuild.com. |
| **GoScriptBuild Client** | Starts the newest installed Client. |
| **GoScriptBuild Creator** | Starts the newest installed Creator. |
| **GoScriptBuild Server** (Start menu) | Starts the newest installed Server. |

**Updating:** use the **GoScriptBuild** shortcut, or run a newer setup file. A newer setup upgrades your install in place and keeps the apps you chose before.
**Uninstalling:** Settings → Apps → GoScriptBuild. This also removes versions the updater downloaded.

### Linux: `GoScriptBuild-<version>-linux-x86_64.flatpak`

```bash
flatpak install --user GoScriptBuild-<version>-linux-x86_64.flatpak
```

Flatpak downloads the Freedesktop runtime from Flathub the first time. Afterwards **GoScriptBuild**, **GoScriptBuild Client**, **GoScriptBuild Creator** and **GoScriptBuild Server** are in your app menu, and website Play buttons open the Client. To update, use the **GoScriptBuild** entry or install a newer `.flatpak` the same way. To remove: `flatpak uninstall io.github.tonygrocerbx.GoScriptBuild`.

### macOS: `GoScriptBuild-<version>-macos-universal.dmg`

Open the `.dmg` and drag the apps to **Applications**. The apps are not notarized yet: the first time, right-click an app and choose **Open**. On macOS, download each new version from the Releases page; automatic updates and side-by-side versions are not available there yet.

### Android: `GoScriptBuild-<version>-android-arm64-client.apk`

The Client only, for 64-bit phones and tablets. Open the file on your phone and allow your browser or file app to install apps when Android asks. The app opens goscriptbuild.com: sign in and press Play. When a new version is out, the app asks to download it, and Android asks you to press Install.

### Versions and updates

GoScriptBuild can keep several versions installed side by side, so worlds whose servers still run an older version keep working:

- Each world on the website shows the version its server runs.
- When you join a server on a **newer** version, GoScriptBuild asks to update. On an **older** version, it asks to download that version too. Your newest version stays installed either way, and **Cancel** downloads nothing.
- Versions before 1.0.6 are no longer offered. If a server still runs one, GoScriptBuild asks whether to join with your newest version instead.
- Open the **GoScriptBuild** shortcut and choose **Versions** to install, remove or start any version.
- Downloads come only from this repository's releases and are checked against the SHA-256 GitHub publishes for each file.

The `GoScriptBuild-<version>-<windows|linux>-x86_64-<client|creator|server>.zip` files on each release are what the updater downloads. You don't need them unless you want a portable copy: unzip and run the program inside.

More help: [Versions and updates](https://tonygrocerbx.github.io/GoScriptBuild-Docs/guides/basics/versions/) in the docs.

## Accounts and your avatar

- Sign in with your **goscriptbuild.com** account in the Client and Creator. Servers validate a single-use join ticket issued by the website — no website login token ever reaches a game server. Guests can still play locally and on LAN without an account.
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

Requirements: **Godot 4.7.2 Mono** and the **.NET 10 SDK**. With the full source (see the note below), build one app at a time — each app has its own assembly folder under `builds/linux/<App>/`:

```bash
./.gsb_build_one.sh CREATOR
./.gsb_build_one.sh CLIENT
./.gsb_build_one.sh SERVER
```

See [`STRUCTURE_MAP.md`](STRUCTURE_MAP.md) for the project layout and the site↔engine API contract.

This repository is the public **MPL-2.0 source export** of the engine: proprietary platform services, terrain, animation tools and avatar assets are stripped out. The full engine source is maintained in a private repository; the release downloads above are built from it.

**Note:** because those parts are missing, this export does not compile into a working game on its own yet (some MPL files still call the stripped code). It is published so the MPL-licensed code can be read, reused and improved; use the release downloads to play or create.

## Community

- Website: [goscriptbuild.com](https://goscriptbuild.com) — play, create, avatar editor, docs
- Docs: [GoScriptBuild Docs](https://tonygrocerbx.github.io/GoScriptBuild-Docs/) — guides, tutorials and the Luau reference
- Discord: [discord.gg/qacaDXMhn](https://discord.gg/qacaDXMhn)
- Matrix: [#goscriptbuild:matrix.org](https://matrix.to/#/#goscriptbuild:matrix.org) (Element or any Matrix client)

## License

Unless otherwise noted:

- Source code is licensed under the Mozilla Public License Version 2.0. Please check [LICENSE](LICENSE) for more info.
- Brand assets, logos, names, and trademarks are not licensed for reuse.
- Third-party assets and native binaries are governed by their own licenses.

GoScriptBuild is based on [Polytoria's open-source engine](https://github.com/Polytoria/polytoria-game), which is licensed under the Mozilla Public License Version 2.0. GoScriptBuild is a separate project and is not affiliated with or endorsed by Polytoria.

Icons: [Tabler Icons](https://github.com/tabler/tabler-icons) (MIT) and Kenney's [Input Prompts](https://kenney.nl/assets/input-prompts) (CC0). Part and terrain textures: [ambientCG](https://ambientcg.com) (CC0). The apps list every third-party license under Settings.

## Contributors

<a href="https://github.com/TonyGroceRBX/Go.Script.Build/graphs/contributors">
  <img src="https://contrib.rocks/image?repo=TonyGroceRBX/Go.Script.Build" />
</a>

Made with [contrib.rocks](https://contrib.rocks).
