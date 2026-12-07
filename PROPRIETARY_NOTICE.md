# GoScriptBuild — Proprietary vs MPL-2.0 Separation

## Proprietary Files (Copyright (c) 2026 Tony Groce. All rights reserved.)

The following files and folders are proprietary and are NOT covered by the MPL-2.0 license.
They must be stripped from any public MPL-2.0 source export.

### Scripts
- `GoScriptBuild/scripts/goscriptbuild/` — All GSB Avatar and platform service code
  - `GoScriptBuild/scripts/goscriptbuild/EOSConfig.cs` — Live Epic Online Services credentials
- `GoScriptBuild/scripts/networking/` — Proprietary EOS networking layer
  - `GoScriptBuild/scripts/networking/EOSWrapper.gd` — GDScript EOSG high-level API wrapper
  - `GoScriptBuild/scripts/networking/EOSNetworkManager.cs` — C# EOS lobby/P2P/network manager

### Assets
- `GoScriptBuild/assets/goscriptbuild/` — All GSB Avatar mesh and texture resources
  - `GoScriptBuild/assets/goscriptbuild/avatar/Head.tres`
  - `GoScriptBuild/assets/goscriptbuild/avatar/Torso.tres`
  - `GoScriptBuild/assets/goscriptbuild/avatar/LeftArm.tres`
  - `GoScriptBuild/assets/goscriptbuild/avatar/RightArm.tres`
  - `GoScriptBuild/assets/goscriptbuild/avatar/LeftLeg.tres`
  - `GoScriptBuild/assets/goscriptbuild/avatar/RightLeg.tres`
  - `GoScriptBuild/assets/goscriptbuild/avatar/claw_thumb.tres`
  - `GoScriptBuild/assets/goscriptbuild/avatar/claw_gripper.tres`

## MPL-2.0 Files

All other source code, assets, scenes, and scripts in this repository are licensed under
the Mozilla Public License, v. 2.0. See `licenses/` for the full MPL-2.0 text.

## Exporting an MPL-2.0-Only Copy

Use `tools/export_public_mpl.sh` to export a clean MPL-2.0-only copy of the repository
with all proprietary folders and files stripped out.
