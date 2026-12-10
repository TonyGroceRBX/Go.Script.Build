# Player Character Model Audit

**Source:** `GoScriptBuild/GoScriptBuild/`
**Status:** Read-only audit — no files modified.
**Date:** 2026-12-07

---

## 1. Model Files

No `.glb` or `.blend` files exist. The player character is assembled from **6 bodypart `ArrayMesh` `.tres` resources**:

| Bodypart | File Path | `resource_name` |
|----------|-----------|-----------------|
| Head | `assets/models/bodyparts/default/Head.tres` | `Pauly_Head` |
| Torso | `assets/models/bodyparts/default/Torso.tres` | `Pauly_Torso` |
| LeftArm | `assets/models/bodyparts/default/LeftArm.tres` | — |
| RightArm | `assets/models/bodyparts/default/RightArm.tres` | — |
| LeftLeg | `assets/models/bodyparts/default/LeftLeg.tres` | — |
| RightLeg | `assets/models/bodyparts/default/RightLeg.tres` | — |

The scene that instantiates them: `scenes/datamodel/GoScriptBuildModel.tscn` (unique_id `cv2cn22hy8yak`). It references all 6 `.tres` as `ext_resource` entries (lines 3–8).

---

## 2. C# Classes

| Class | File | Notes |
|-------|------|-------|
| `CharacterModel` | `scripts/datamodel/CharacterModel.cs` | Base class; defines states (Idle/Walking/Running/Jumping/Climbing) and blend enums (Sitting, ToolHoldLeft/Right, LookX/Y) |
| `CustomCharacterModel` | `scripts/datamodel/CustomCharacterModel.cs` | Adds `MeshAsset` + `AnimationPlayer` lookup via `FindAnimationPlayer()` |
| `GoScriptBuildModel` | `scripts/datamodel/GoScriptBuildModel.cs:21` | Final player model (`CharacterModel` subclass); hardcodes node paths `Character/Poly/Skeleton3D/...` |
| `Animator` | `scripts/datamodel/Animator.cs` | Wraps `AnimationTree`; imports animations at runtime into `AnimationPlayer` |
| `CharacterAnimHelper` | `scripts/shared/misc/CharacterAnimHelper.cs` | Bridges `CharacterModel` state → Godot |

---

## 3. Node & Bone Hierarchy (`scenes/datamodel/GoScriptBuildModel.tscn`)

Root: `Node3D` (the `GoScriptBuildModel` GD node itself)

```
Character (Node3D, unique_id=1061713509)        ← parent="." 
  └─ Poly (Node3D, unique_id=1897468149)        ← parent="Character"
      ├─ Skeleton3D (unique_id=617993084)        ← parent="Character/Poly"
      │   ├─ Bones (13 total, from Skin bind):
      │   │   LowerTorso, UpperTorso, Head_2
      │   │   UpperArm.R, LowerArm.R, Hand.R
      │   │   UpperArm.L, LowerArm.L, Hand.L
      │   │   UpperLeg.R, LowerLeg.R
      │   │   UpperLeg.L, LowerLeg.L
      │   ├─ O_Head (BoneAttachment3D)            → HeadAttachment (Node3D)
      │   ├─ O_Hand_R (BoneAttachment3D)          → RightHandAttachment
      │   ├─ O_LowerArm_R (BoneAttachment3D)      → RightElbowAttachment
      │   ├─ O_UpperArm_R (BoneAttachment3D)      → RightShoulderAttachment
      │   ├─ O_Hand_L (BoneAttachment3D)          → LeftHandAttachment
      │   ├─ O_LowerArm_L (BoneAttachment3D)      → LeftElbowAttachment
      │   ├─ O_UpperArm_L (BoneAttachment3D)      → LeftShoulderAttachment
      │   ├─ O_UpperTorso (BoneAttachment3D)      → UpperTorsoAttachment
      │   ├─ O_LowerLeg_R (BoneAttachment3D)      → RightKneeAttachment
      │   ├─ O_UpperLeg_R (BoneAttachment3D)      → RightLegAttachment
      │   ├─ O_LowerLeg_L (BoneAttachment3D)      → LeftKneeAttachment
      │   ├─ O_UpperLeg_L (BoneAttachment3D)      → LeftLegAttachment
      │   ├─ O_LowerTorso (BoneAttachment3D)      → LowerTorsoAttachment
      │   ├─ RagdollBone (PhysicalBoneSimulator3D)
      │   │   ├─ Physical Bone LowerTorso (+CollisionShape3D)
      │   │   ├─ Physical Bone UpperTorso (+CollisionShape3D)
      │   │   ├─ Physical Bone Head (+CollisionShape3D)
      │   │   ├─ Physical Bone UpperArm_R (+CollisionShape3D)
      │   │   ├─ Physical Bone LowerArm_R (+CollisionShape3D)
      │   │   ├─ Physical Bone UpperArm_L (+CollisionShape3D)
      │   │   ├─ Physical Bone LowerArm_L (+CollisionShape3D)
      │   │   ├─ Physical Bone UpperLeg_R (+CollisionShape3D)
      │   │   ├─ Physical Bone UpperLeg_L (+CollisionShape3D)
      │   │   ├─ Physical Bone LowerLeg_L (+CollisionShape3D)
      │   │   └─ Physical Bone LowerLeg_R (+CollisionShape3D)
      │   ├─ Head (MeshInstance3D, unique_id=1883675003)
      │   ├─ Torso (MeshInstance3D, unique_id=963869532)
      │   ├─ LeftArm (MeshInstance3D, unique_id=1365283376)
      │   ├─ RightArm (MeshInstance3D, unique_id=359062912)
      │   ├─ LeftLeg (MeshInstance3D, unique_id=1726234152)
      │   └─ RightLeg (MeshInstance3D, unique_id=32095518)
      └─ AnimationPlayer (unique_id=989824973)    ← parent="Character"
          └─ (AnimationLibrary with 31 built-in animations, see below)
  └─ AnimationTree (unique_id=205671765)        ← parent="."
```

**Critical hardcoded paths** (`GoScriptBuildModel.cs:265–285`):
- `Skeleton` → `GDNode.GetNode<Skeleton3D>("Character/Poly/Skeleton3D")`
- `HeadMeshInstance` → `.../Skeleton3D/Head`
- `TorsoMeshInstance` → `.../Skeleton3D/Torso`
- `LeftArmMeshInstance` → `.../Skeleton3D/LeftArm`
- `RightArmMeshInstance` → `.../Skeleton3D/RightArm`
- `LeftLegMeshInstance` → `.../Skeleton3D/LeftLeg`
- `RightLegMeshInstance` → `.../Skeleton3D/RightLeg`
- `Pivot` → `Character/Poly`
- `AnimTree` → `AnimationTree` (sibling of `Character`)

**Attachment paths** (`GoScriptBuildModel.cs:660–674`) — tool/clothing attach points:
- `Head` → `Character/Poly/Skeleton3D/O_Head/HeadAttachment`
- `UpperTorso` → `.../O_UpperTorso/UpperTorsoAttachment`
- `LowerTorso` → `.../O_LowerTorso/LowerTorsoAttachment`
- `ShoulderLeft` → `.../O_UpperArm_L/LeftShoulderAttachment`
- `ShoulderRight` → `.../O_UpperArm_R/RightShoulderAttachment`
- `ElbowLeft` → `.../O_LowerArm_L/LeftElbowAttachment`
- `ElbowRight` → `.../O_LowerArm_R/RightElbowAttachment`
- `HandLeft` → `.../O_Hand_L/LeftHandAttachment`
- `HandRight` → `.../O_Hand_R/RightHandAttachment`
- `LegLeft` → `.../O_UpperLeg_L/LeftLegAttachment`
- `LegRight` → `.../O_UpperLeg_R/RightLegAttachment`
- `KneeLeft` → `.../O_LowerLeg_L/LeftKneeAttachment`
- `KneeRight` → `.../O_LowerLeg_R/RightKneeAttachment`

---

## 4. All 31 Animation Names

From `AnimationPlayer` library in `.tscn`:

| # | Animation | Loop Mode | Length |
|---|-----------|-----------|--------|
| 1 | Agree | none | 2.0s |
| 2 | Climb | loop | 1.33s |
| 3 | Dance | loop | 1.33s |
| 4 | Dance2 | loop | 1.33s |
| 5 | Disagree | none | — |
| 6 | Disappointed | none | — |
| 7 | Fall | none | — |
| 8 | FallPanicBegin | none | — |
| 9 | Helicopter | none | — |
| 10 | Idle | none | — |
| 11 | Idling_00 | none | — |
| 12 | Idling_01 | none | — |
| 13 | Jump | none | — |
| 14 | LookDown | none | — |
| 15 | LookLeft | none | — |
| 16 | LookRight | none | — |
| 17 | LookUp | none | — |
| 18 | PanicFall | none | — |
| 19 | Point | oneshot | — |
| 20 | Run | none | — |
| 21 | Scream | oneshot | — |
| 22 | Sit | none | — |
| 23 | SitOnSeat | none | — |
| 24 | StrafeRight | none | — |
| 25 | ToolDrink | oneshot | — |
| 26 | ToolEat | oneshot | — |
| 27 | ToolHold | none | — |
| 28 | ToolSlash | oneshot | — |
| 29 | Walk | none | — |
| 30 | WalkBackwards | none | — |
| 31 | Wave | oneshot | — |

Plus **13 emote animations imported at runtime** in `GoScriptBuildModel.cs:391–412` (mapped via `Animator.ImportAnimationRaw`/`ImportOneShotAnimationRaw`):
- `emote_dance` → "Dance", `emote_helicopter` → "Helicopter", `emote_sit` → "Sit", `emote_dance2` → "Dance2"
- `emote_wave` → "Wave", `emote_point` → "Point", `emote_disagree` → "Disagree", `emote_agree` → "Agree"
- `emote_scream` → "Scream", `emote_disappointed` → "Disappointed"
- `slash` → "ToolSlash", `eat` → "ToolEat", `drink` → "ToolDrink"

**Emote lists** (`Player.cs:447–482`):
- EmoteWheelList: wave, dance, dance2, helicopter, sit, agree, disagree
- EmoteList: wave, dance, helicopter, sit, point, agree, disagree, scream, dance2, disappointed
- OneShotEmoteList: wave, point, disagree, agree, scream, disappointed

---

## 5. Blend Parameters

Used by `RecvBlendValue` (`GoScriptBuildModel.cs:686–700`):

| Blend Enum | AnimationTree Parameter Path |
|------------|------------------------------|
| Sitting | `parameters/Sit/blend_amount` |
| ToolHoldLeft | `parameters/GearHold_L/blend_amount` |
| ToolHoldRight | `parameters/GearHold_R/blend_amount` |
| LookX | `parameters/LookXAdd/add_amount` |
| LookY | `parameters/LookYAdd/add_amount` |
| TimeScale (speed) | `parameters/TimeScale/scale` |

---

## 6. BodyColors Mapping (`GoScriptBuildModel.cs:89–153`)

Each limb uses its own `ShaderMaterial` with `_albedoParam`:
- HeadColor → `_headMat`
- TorsoColor → `_torsoMat`
- LeftArmColor → `_leftArmMat`
- RightArmColor → `_rightArmMat`
- LeftLegColor → `_leftLegMat`
- RightLegColor → `_rightLegMat`
- Default face texture: `assets/textures/client/character/DefaultFace.png` (line 58)

---

## 7. Clothing System (`GoScriptBuildModel.cs:480–513`)

- Clothing textures are baked into a 1024×1024 composite image, applied to all 5 limb materials (`LimbMats`) via `_albedoTexParam`.
- Head uses a separate material (face texture not baked into composite).

---

## 8. Key Implications for Mesh Swap / Animation Editor

1. **Skeleton bone names must be preserved exactly**: `LowerTorso`, `UpperTorso`, `Head_2`, `UpperArm.R/L`, `LowerArm.R/L`, `Hand.R/L`, `UpperLeg.R/L`, `LowerLeg.R/L`. Any rename breaks all 31 animation tracks (they target `Poly/Skeleton3D:<bone>`).
2. **MeshInstance3D node names under Skeleton3D must be preserved**: `Head`, `Torso`, `LeftArm`, `RightArm`, `LeftLeg`, `RightLeg` — these are hardcoded in `GoScriptBuildModel.cs:268–273`.
3. **BoneAttachment3D attachment points must be preserved**: `O_Head`, `O_UpperTorso`, `O_LowerTorso`, `O_UpperArm_L/R`, `O_LowerArm_L/R`, `O_Hand_L/R`, `O_UpperLeg_L/R`, `O_LowerLeg_L/R` — tool/clothing attachments depend on these.
4. **AnimationPlayer must remain a sibling of `Character`** (not under it), and `AnimationTree` must remain a sibling of `Character` — both are resolved by name in `Init()`.
5. **Default face texture** `DefaultFace.png` is loaded at line 58 and applied when `FaceImage` is null.
6. The `.tres` bodypart meshes are `ArrayMesh` resources with embedded `Skin` (bind poses). Swapping the mesh requires matching the skeleton bind poses or re-binding.

No files were modified during this audit.
