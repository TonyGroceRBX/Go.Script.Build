# Avatar UV Templates

This directory contains specifications for official Shirt and Pants UV templates for the GSB character.

## Template Files

- `gsb_shirt_template.json` — Specification for the 1024×1024 Shirt UV template (Torso + LeftArm + RightArm nets)
- `gsb_pants_template.json` — Specification for the 1024×1024 Pants UV template (LeftLeg + RightLeg nets)
- `gsb_shirt_template.png` — Rendered shirt template (1024×1024, per-direction panels)
- `gsb_pants_template.png` — Rendered pants template (1024×1024, per-direction panels)
- `gsb_shirt_outline_only.png` — Transparent outline layer for painting over
- `gsb_pants_outline_only.png` — Transparent outline layer for painting over

## Authoring Source of Truth

Default authoring templates are produced from SVG geometry + PNG pixels using
`GoScriptBuild/scripts/convert_clothing_template.py`:

- SVG geometry (region-coded fills) = authoritative template region shapes
- PNG pixels = paint content within those regions

Authoritative sources (kept outside the repo):
- `/home/tony/Pictures/correctsizeshirtspants/shirt.svg` + `shirt.png`
- `/home/tony/Pictures/correctsizeshirtspants/pants.svg` + `pants.png`

## Body-Part Coverage

- **Shirt**: Torso + LeftArm + RightArm only
- **Pants**: LeftLeg + RightLeg only
- **Head** and **Claws** are never clothed (they keep base skin/limb color)

## Template Layout

Each body part has 6 per-direction panels (FRONT, BACK, LEFT, RIGHT, TOP, BOTTOM) at fixed engine pixel rects on a 1024×1024 canvas. The engine shader (`limb.gdshader`) selects the sub-panel by the fragment's model-space face-normal direction (see `select_panel()`), so artists can paint each side of each body part independently.

Panel rects (pixels) are defined in `GoScriptBuildModel.cs` (`_shirtPanels` / `_pantsPanels`) and mirrored in the web preview (`CharacterPreview.tsx`).

## Zero Forced Clothing

Character models spawn with clean default body colors. Shirt and Pants templates are **not** applied by default. They are only overlaid when a Shirt or Pants texture PNG is assigned in Creator/Appearance. Transparent areas of the clothing texture preserve the base skin/limb color underneath.

## Converter (SVG + PNG -> GSB-ready texture)

Generate the default templates from the authoritative SVG+PNG sources:

```
~/.venvs/gltf/bin/python convert_clothing_template.py \
    --mode shirt --target gsb-panel-composite \
    --svg /home/tony/Pictures/correctsizeshirtspants/shirt.svg \
    --png /home/tony/Pictures/correctsizeshirtspants/shirt.png \
    --output new-branding/templates/shirt_template.png

~/.venvs/gltf/bin/python convert_clothing_template.py \
    --mode pants --target gsb-panel-composite \
    --svg /home/tony/Pictures/correctsizeshirtspants/pants.svg \
    --png /home/tony/Pictures/correctsizeshirtspants/pants.png \
    --output new-branding/templates/pants_template.png
```

Output is a 1024×1024 RGBA panel-composite matching `_shirtPanels`/`_pantsPanels`, with edge bleed and transparent body regions.

## UV-Space Clothing (Advanced)

For a UV-accurate workflow (no normal-based panel remap), use the converter tools in `GoScriptBuild/scripts/`:

1. `transfer_clothing_uvs.py` — Transfers TEXCOORD_0 UVs from `gsbPlayerModelWork/gsb_rigged_avatar_uv.glb` into the runtime `gsb_rigged_avatar.glb` (preserves skins/animations/nodes/materials/surface names). Backs up the original GLB as `.bak`.

2. `bake_clothing.py` — Bakes a panel template into a UV-space 1024×1024 texture:
   ```
   ~/.venvs/gltf/bin/python bake_clothing.py \
       --template new-branding/templates/shirt_template.png \
       --output baked_shirt.png --part-group shirt --mode baked-uv
   ~/.venvs/gltf/bin/python bake_clothing.py \
       --template new-branding/templates/pants_template.png \
       --output baked_pants.png --part-group pants --mode baked-uv
   ```

   Output is a deterministic baked UV-space texture with edge bleed.

3. In `limb.gdshader`, set `use_uv_clothing = true` to sample the baked UV-space texture directly at mesh UV (bypasses normal-based panel remap). Set `false` (default) for the legacy panel-template workflow.

## Accessory Compatibility

All legacy accessories are wired onto AvatarGLB safely:
- **Shirts & Pants**: Applied via `Clothing` instances with `ImageAsset` textures, baked into a 1024×1024 composite texture applied to limb shader materials (`albedo_texture`).
- **Face**: Applied via `FaceImage` property to the head material (`_albedoTexParam`).
- **Hats**: Attached via `GetNode3DAttachment()` creating `BoneAttachment3D` nodes on skeleton bones at Scale = 7.0f.
- **Tools**: Attached to RightHand (`mixamorigRightHand`) via `Player.HoldingTool` and `InternalAttachTool()`.
