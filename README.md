<img src="docs/header.svg" width="100%">

# GoScriptBuild

[![License: MPL 2.0](https://img.shields.io/badge/License-MPL_2.0-brightgreen.svg)](https://opensource.org/licenses/MPL-2.0)
[![Godot Engine](https://img.shields.io/badge/Godot-4.7-blue?logo=godot-engine)](https://godotengine.org/)
[![.NET](https://img.shields.io/badge/.NET-10-purple?logo=dotnet)](https://dotnet.microsoft.com/)

GoScriptBuild is a standalone 3D multiplayer game engine and platform built on top of the [Godot Engine](https://godotengine.org/). It provides tools for creating your own multiplayer games with server-client architecture, synchronized state replication, and scripting powered by [Luau](https://luau.org/). Everything runs locally — **no website or online account is required**, and you fully own everything you build.

![15 Seconds by phoe](docs/creator.png)

## Slogans
- Polytoria is Go.Script.Build()
- Claude is Thinking
- Localhost is Globally Accessible

## Getting the Software

Download the latest version from the [Releases](https://github.com/TonyGroceRBX/Go.Script.Build/releases) page. For each operating system there is an **installer** and a **portable (no-install) folder**:

- **Windows:** run the `.msi` installer, or unzip the portable folder and run the binary.
- **macOS:** run the installer `.command`, or unzip the portable folder and open the `.app`.
- **Linux:** run `bash install.sh`, or unzip the portable folder and run the binary directly.

### Apps
- **GoScriptBuild** — play games.
- **GoScriptBuild Creator** — build your own games and host servers.
- **GoScriptBuild Launcher** — join servers.
- **GoScriptBuild Host** — host a server with a live dashboard.

All four apps are available for Windows, macOS and Linux.

### Accounts
Accounts are stored locally on the machine running the server (no central service). A default admin account is created on first run:

- **Username:** `admin`
- **Password:** `admin12`

Change the password in-game after first login. The admin account can only be used from the host machine.

## Hosting a dedicated server (join by IP)
Anyone can join a dedicated server over the internet — no account/directory service required:

1. Open **GoScriptBuild Host** (or the Creator's Play menu), pick a world, set the name/genre/max players/port, and click **Start Server**.
2. Share your **public IP** and the **port** (default `24221`) with your players.
3. Players open **GoScriptBuild Launcher**, type the IP:port under **Join by address**, and click **Join**. Every server you join is saved automatically (Minecraft-style) under the **Saved** tab.
4. On your router/firewall, forward the game port (default **UDP 24221**) to the host machine. For the Saved tab to show **Online**, also forward the discovery port (**UDP 24222**).

The host server is saved automatically. To bring it back up after a restart, click **Restart Saved Server** — it restarts on the same port, so players who saved the IP:port can rejoin right away.

## Contributing

Contributing guides are currently a work in progress.

Meanwhile, you can join the [GoScriptBuild](https://discord.gg/rqd3BjUQ8k)) Discord server if you have any questions!

🚀 We now have an official Matrix community chat!
In keeping with GoScriptBuild's focus on open-source and decentralized platforms, you can now chat with us, share your builds, and get dev updates over on Matrix (via Element or any Matrix client):
🔗 Join here: https://matrix.to/#/#goscriptbuild:matrix.org
Feel free to hop in and say hi!

## License

Unless otherwise noted:
- Source code is licensed under Mozilla Public License Version 2.0. Please check [LICENSE](/LICENSE) for more info.
- Brand assets, logos, names, and trademarks are not licensed for reuse.
- Third-party assets and native binaries are governed by their own licenses. Please refer to the respective repositories and documentation for more information.

## Contributors

<a href="https://github.com/TonyGroceRBX/Go.Script.Build/graphs/contributors">
  <img src="https://contrib.rocks/image?repo=TonyGroceRBX/Go.Script.Build" />
</a>

Made with [contrib.rocks](https://contrib.rocks).
