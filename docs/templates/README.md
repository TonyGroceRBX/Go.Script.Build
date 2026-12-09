# Avatar UV Templates

This directory contains specifications for official Shirt and Pants UV templates.

## Template Files

- `gsb_shirt_template.json` — Specification for the 1024×1024 Shirt UV template (Torso + LeftArm + RightArm nets)
- `gsb_pants_template.json` — Specification for the 1024×1024 Pants UV template (Torso hip/waistband + LeftLeg + RightLeg nets)

## Usage

These JSON files describe the UV layout, bend guides, and margin guides that should be rendered into PNG files (`gsb_shirt_template.png`, `gsb_pants_template.png`). The actual PNG files must be created using an image editing tool following these specifications.

## Zero Forced Clothing

Character models spawn with clean default body colors. Shirt and Pants templates are **not** applied by default. They are only overlaid when a Shirt or Pants texture PNG is assigned in Creator/Appearance. Transparent areas of the clothing texture preserve the base skin/limb color underneath.

## Accessory Compatibility

All legacy accessories are wired onto AvatarGLB safely:
- **Shirts & Pants**: Applied via `Clothing` instances with `ImageAsset` textures, baked into a 1024×1024 composite texture applied to limb shader materials (`albedo_texture`). UV modifications use `MeshDataTool` on `ARRAY_TEX_UV` only, preserving 100% of `ARRAY_BONES`, `ARRAY_WEIGHTS`, vertices, and normals.
- **Face**: Applied via `FaceImage` property to the head material (`_albedoTexParam`).
- **Hats**: Attached via `GetNode3DAttachment()` creating `BoneAttachment3D` nodes on skeleton bones (Head, Torso, LeftArm, RightArm, LeftLeg, RightLeg) at Scale = 7.0f.
- **Tools**: Attached to RightHand (`mixamorigRightHand`) via `Player.HoldingTool` and `InternalAttachTool()`.
