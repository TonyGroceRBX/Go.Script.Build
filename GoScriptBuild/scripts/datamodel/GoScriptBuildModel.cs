// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using GoScriptBuild.Datamodel.Resources;
using GoScriptBuild.Networking;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Scripting;
using GoScriptBuild.Shared;
using GoScriptBuild.Shared.Misc;
using GoScriptBuild.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GoScriptBuild.Datamodel;

[Instantiable]
public sealed partial class GoScriptBuildModel : CharacterModel
{
	private const double NetLookBlendUpdateInterval = 0.1;
	private double _lastNetUpdateTime = 0.0;

	private static readonly BoxShape3D _collisionBox = new() { Size = new(2f, 5.8f, 1f) };
	// The body box stops below the head (top at 2.8 * NodeSize, head top at 4 * NodeSize).
	// A second box covers the head so raises rays, touch and bullets hit it too.
	private static readonly BoxShape3D _headCollisionBox = new() { Size = new(1.5f, 1.5f, 1.5f) };
	private const float HeadCollisionOffsetY = 6.24f; // from the pivot at -3: centre = 3.24 * NodeSize
	internal Node3D? CollisionPivot;
	internal CollisionShape3D? HeadCollisionShape;
	internal CollisionShape3D? CollisionShape;
	private Physical? _oldPhyParent;

	internal MeshInstance3D HeadMeshInstance = null!;
	internal MeshInstance3D TorsoMeshInstance = null!;
	internal MeshInstance3D LeftArmMeshInstance = null!;
	internal MeshInstance3D RightArmMeshInstance = null!;
	internal MeshInstance3D LeftLegMeshInstance = null!;
	internal MeshInstance3D RightLegMeshInstance = null!;
	internal Node3D Pivot = null!;
	internal Node3D? AvatarGLB = null!;
	internal Node3D? LeftHandPivot;
	internal Node3D? RightHandPivot;
	internal MeshInstance3D? LeftHandClawThumb;
	internal MeshInstance3D? LeftHandClawGripper;
	internal MeshInstance3D? RightHandClawThumb;
	internal MeshInstance3D? RightHandClawGripper;

	private const float BlendSpeed = 5f;
	private const float LookBlendSpeed = 15f;
	private static readonly Color _defaultBodyColor = Colors.White;
	private static readonly Color _warmSkinTone = new Color(0.96f, 0.72f, 0.55f);
	private static readonly Color _cobaltBlue = new Color(0.12f, 0.44f, 0.92f);
	private static readonly Color _charcoalGray = new Color(0.20f, 0.22f, 0.25f);

	// Logical size of the GSB clothing designer sheet (docs/templates/README.md).
	private const int ClothingWidth = 585;
	private const int ClothingHeight = 559;
	// New high-resolution sheets are 1170 x 1118 (2x). The old 585 x 559 sheets still
	// load and are scaled up into the same fixed atlas, so UV2 never changes.
	private const int ClothingScale = 2;
	private const int ClothingSheetWidth = ClothingWidth * ClothingScale;
	private const int ClothingSheetHeight = ClothingHeight * ClothingScale;
	// Old GSB uploads are 1024x1024 in model UV space and keep working in legacy mode.
	private const int LegacyClothingSize = 1024;
	private const Image.Format ClothingFormat = Image.Format.Rgba8;
	private static readonly Rect2I _clothingRect = new(0, 0, ClothingSheetWidth, ClothingSheetHeight);

	private int _loadAppearanceCount = 0;
	private float _handClampTarget = 0f;
	private float _handClampCurrent = 0f;
	private const float HandClampSpeed = 6f;

	internal Skeleton3D Skeleton = null!;
	internal AnimationPlayer AnimPlayer = null!;
	internal AnimationTree AnimTree = null!;
	private VisibleOnScreenNotifier3D? _screenNotifier;
	private bool _isOnScreen;
	private double _skippedAnimTime;

	private AnimationPlayer? _glbAnimPlayer;
	private bool _isSitting;
	private string? _glbIdleClip;
	private string? _glbDeathClip;
	private bool _deathPlaying;
	private string? _glbWalkClip;
	private string? _glbRunClip;
	private string? _glbJumpClip;
	private string? _glbSitClip;
	private string? _glbSprintLeftClip;
	private string? _glbSprintRightClip;
	private string? _glbJumpStartClip;
	private string? _glbJumpLandClip;
	private string? _glbWalkForwardLeftClip;
	private string? _glbWalkForwardRightClip;
	private string? _glbWalkBackwardLeftClip;
	private string? _glbWalkBackwardRightClip;
	private string? _glbStrafeLeftClip;
	private string? _glbStrafeRightClip;
	private string? _glbCurrentClip;
	private string? _glbToolIdleClip;
	private string? _glbIdleTalkingClip;
	private bool _isHoldingTool;
	/// <summary>
	/// Cached Fish Overhand Idle track-0.0 rotations for the 4 right-arm bones only,
	/// so the right arm stays raised holding the tool during Walk/Sprint/Jump.
	/// </summary>
	private readonly Dictionary<string, Quaternion> _rightArmIdleRotations = [];
	private float _voiceCooldown;
	private float _chatCooldown;
	private float _lastYaw;
	private float _targetLeanZ;
	private bool _wasJumping;
	private float _jumpLandTimer;
	private float _locomotionHoldTimer;
	private Vector3 _lastWorldPos;
	private Vector3 _smoothedHorizVel;
	private float _debugLogTimer;

	private static readonly Shader _limbShader = GD.Load<Shader>("res://resources/shaders/character/limb.gdshader");
	private static readonly Shader _transparentLimbShader = GD.Load<Shader>("res://resources/shaders/character/limb_transparent.gdshader");
	private static readonly Texture2D _defaultFace = GD.Load<Texture2D>("res://assets/textures/client/character/DefaultFace.png");
	private static readonly StringName _albedoParam = "albedo";
	private static readonly StringName _albedoTexParam = "albedo_texture";

	private ImageAsset? _faceImage;
	private MeshAsset? _bodyMesh;
	private readonly ShaderMaterial _headMat = CreateHeadMaterial();
	private readonly ShaderMaterial _neckMat = new() { Shader = _limbShader };
	private readonly ShaderMaterial _torsoMat = new() { Shader = _limbShader };
	private readonly ShaderMaterial _leftArmMat = new() { Shader = _limbShader };
	private readonly ShaderMaterial _rightArmMat = new() { Shader = _limbShader };
	private readonly ShaderMaterial _leftLegMat = new() { Shader = _limbShader };
	private readonly ShaderMaterial _rightLegMat = new() { Shader = _limbShader };
	private readonly StandardMaterial3D _clawSkinMat = new() { AlbedoColor = _warmSkinTone, AlbedoTexture = null, Roughness = 0.85f };
	private readonly StandardMaterial3D _rightClawSkinMat = new() { AlbedoColor = _warmSkinTone, Roughness = 0.85f };
	private ShaderMaterial[] LimbMats => [_torsoMat, _leftArmMat, _rightArmMat, _leftLegMat, _rightLegMat];
	private PhysicalBoneSimulator3D _ragdollBoneSim = null!;
	private PhysicalBoneSimulator3D? _lastPhysicalBoneSim = null!;
	private readonly Dictionary<string, float> _blendTargets = [];
	private static readonly Dictionary<string, StringName> _blendParamNames = [];
	private static StringName? _timeScaleParamName;
	private int _toBeLoadedCount = 0;

	// Editable animation speed config (loaded from avatar_anim_config.json, with user:// override).
	private sealed class AnimSpeedConfig
	{
		public float WalkReferenceSpeed { get; set; } = 12.0f;
		public float WalkMinSpeedScale { get; set; } = 0.65f;
		public float WalkMaxSpeedScale { get; set; } = 1.65f;
		public float SprintReferenceSpeed { get; set; } = 22.0f;
		public float SprintMinSpeedScale { get; set; } = 0.85f;
		public float SprintMaxSpeedScale { get; set; } = 1.75f;
		public float IdleSpeedScale { get; set; } = 1.0f;
		public float JumpSpeedScale { get; set; } = 1.0f;
	}
	private AnimSpeedConfig _animConfig = new();
	private bool _faceLoaded = false;
	private float _lastLookBlendX = 0;
	private float _lastLookBlendY = 0;
	private bool _faceOverrided = false;
	private bool _bodyOverrided = false;
	private CharacterAnimHelper _helper = null!;
	private readonly Dictionary<CharacterAttachmentEnum, Dynamic> _attachmentEnumToDyn = [];
	private PackedScene? _bodyPkScene;
	private bool _updateClothDirty = false;

	public PhysicalBone3D? VelocityPhysicalBone;

	[Editable, ScriptProperty, Export, SyncVar]
	public Color HeadColor
	{
		get => MatGetAlbedo(_headMat);
		set
		{
			MatSetAlbedo(_headMat, value);
			// The neck is skin, so it always uses the head colour.
			MatSetAlbedo(_neckMat, value);
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty, SyncVar]
	public Color TorsoColor
	{
		get => MatGetAlbedo(_torsoMat);
		set
		{
			MatSetAlbedo(_torsoMat, value);
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty, SyncVar]
	public Color LeftArmColor
	{
		get => MatGetAlbedo(_leftArmMat);
		set
		{
			MatSetAlbedo(_leftArmMat, value);
			_clawSkinMat.AlbedoColor = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty, SyncVar]
	public Color RightArmColor
	{
		get => MatGetAlbedo(_rightArmMat);
		set
		{
			MatSetAlbedo(_rightArmMat, value);
			_rightClawSkinMat.AlbedoColor = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty, SyncVar]
	public Color LeftLegColor
	{
		get => MatGetAlbedo(_leftLegMat);
		set
		{
			MatSetAlbedo(_leftLegMat, value);
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty, SyncVar]
	public Color RightLegColor
	{
		get => MatGetAlbedo(_rightLegMat);
		set
		{
			MatSetAlbedo(_rightLegMat, value);
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty, NoSync, Attributes.Obsolete("Use FaceImage instead"), CloneIgnore]
	public int FaceID
	{
		get => (int)((_faceImage is GSBImageAsset polyImg) ? polyImg.ImageID : 0);
		set
		{
			if (value == 0) { FaceImage = null; return; }
			GSBImageAsset imgAsset = new();
			FaceImage = imgAsset;
			imgAsset.ImageID = (uint)value;
		}
	}

	[Editable, ScriptProperty, SyncVar]
	public ImageAsset? FaceImage
	{
		get => _faceImage;
		set
		{
			if (_faceImage != null && _faceImage != value)
			{
				_faceImage.ResourceLoaded -= OnFaceLoaded;
				_faceImage.UnlinkFrom(this);
			}
			_faceImage = value;

			// Clear current face
			_headMat.SetShaderParameter(_albedoTexParam, _defaultFace);
			if (_faceImage != null)
			{
				_faceOverrided = true;
				_faceLoaded = false;
				AddLoadCount();
				_faceImage.LinkTo(this);
				_faceImage.ResourceLoaded += OnFaceLoaded;

				if (_faceImage.IsResourceLoaded && _faceImage.Resource != null)
				{
					OnFaceLoaded(_faceImage.Resource);
				}
				else
				{
					_faceImage.QueueLoadResource();
				}
			}
			else
			{
				// Set to default face
				_headMat.SetShaderParameter(_albedoTexParam, _defaultFace);
			}
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public MeshAsset? BodyMesh
	{
		get => _bodyMesh;
		set
		{
			if (_bodyMesh != null && _bodyMesh != value)
			{
				_bodyMesh.ResourceLoaded -= OnBodyLoaded;
				_bodyMesh.UnlinkFrom(this);
			}
			OnBodyLoaded(null);
			_bodyMesh = value;
			if (_bodyMesh != null)
			{
				AddLoadCount();
				_bodyOverrided = true;
				_bodyMesh.LinkTo(this);
				_bodyMesh.ResourceLoaded += OnBodyLoaded;
				if (_bodyMesh.IsResourceLoaded && _bodyMesh.Resource != null)
				{
					OnBodyLoaded(_bodyMesh.Resource);
				}
				else
				{
					_bodyMesh.QueueLoadResource();
				}
			}
			OnPropertyChanged();
		}
	}

	[ScriptProperty] public bool Ragdolling { get; private set; } = false;
	[ScriptProperty] public Vector3 RagdollPosition => VelocityPhysicalBone == null ? Vector3.Zero : VelocityPhysicalBone.GlobalPosition;
	[ScriptProperty] public Vector3 RagdollRotation => VelocityPhysicalBone == null ? Vector3.Zero : VelocityPhysicalBone.GlobalRotationDegrees.FlipEuler();

	// These two's not reliable yet, as it doesn't wait for mesh to load. TODO: Come back and fix
	public bool IsAvatarLoaded { get; private set; } = false;
	public event Action? AvatarLoaded;

	[ScriptProperty] public GSBSignal RagdollStarted { get; private set; } = new();
	[ScriptProperty] public GSBSignal RagdollStopped { get; private set; } = new();

	public override void InitOverrides()
	{
		HeadColor = _warmSkinTone;
		TorsoColor = _cobaltBlue;
		LeftArmColor = _warmSkinTone;
		RightArmColor = _warmSkinTone;
		LeftLegColor = _charcoalGray;
		RightLegColor = _charcoalGray;
		base.InitOverrides();
	}

	public override void Init()
	{
		FaceImage = null;

		_helper = new() { Name = "CharacterHelper", Target = this };
		Globals.Singleton.AddChild(_helper, true);

		Skeleton = GDNode.GetNode<Skeleton3D>("Character/Poly/Skeleton3D");
		Skeleton.ShowRestOnly = false;
		_ragdollBoneSim = GDNode.GetNode<PhysicalBoneSimulator3D>("Character/Poly/Skeleton3D/RagdollBone");

		AvatarGLB = GDNode.GetNodeOrNull<Node3D>("Character/Poly/AvatarGLB");
		bool avatarGLBLoaded = false;
		int surfaceCount = 0;

		if (AvatarGLB != null)
		{
			// Dynamically load and instance the glb PackedScene as a child of AvatarGLB
			var glbScene = GD.Load<PackedScene>("res://assets/goscriptbuild/avatar/gsb_rigged_avatar.glb");
			if (glbScene != null)
			{
				var glbRoot = glbScene.Instantiate<Node3D>();
				glbRoot.Name = "AvatarGLBContent";
				AvatarGLB.AddChild(glbRoot);
				avatarGLBLoaded = true;
			}
		}

		if (AvatarGLB != null)
		{
			AvatarGLB.Visible = true;
			AvatarGLB.Scale = new Vector3(7.0f, 7.0f, 7.0f);
			AvatarGLB.Position = Vector3.Zero;

			// Recursively find all MeshInstance3D surfaces within AvatarGLB
			var surfaces = FindNodesOfType<MeshInstance3D>(AvatarGLB);
			surfaceCount = surfaces.Count;

			// Map glb surfaces to body parts by explicit surface name (gsb_rigged_avatar.glb layout).
			// Bounding-box guessing mis-assigned the hand surfaces (Surface_7/_10, center Y~1.4) to the
			// Torso slot and the forearms (Surface_6/_9) to the Arm slots, so shirts/pants never reached
			// the real torso/upper-arm/leg meshes. Surface_6/_7/_9/_10 are forearm+hand "claw" surfaces
			// and are intentionally skin-only.
			foreach (var m3d in surfaces)
			{
				switch (m3d.Name.ToString())
				{
					case "Surface_1": RightLegMeshInstance = m3d; break;
					case "Surface_2": LeftLegMeshInstance = m3d; break;
					case "Surface_3": TorsoMeshInstance = m3d; break;
					case "Surface_4": HeadMeshInstance = m3d; break;
					case "Surface_5": RightArmMeshInstance = m3d; break;
					case "Surface_8": LeftArmMeshInstance = m3d; break;
				}
			}

			// Recursively find Skeleton3D
			var skeletons = FindNodesOfType<Skeleton3D>(AvatarGLB);
			if (skeletons.Count > 0)
			{
				Skeleton = skeletons[0];
				Skeleton.ShowRestOnly = false;
				_ragdollBoneSim = Skeleton.GetNodeOrNull<PhysicalBoneSimulator3D>("RagdollBone");
			}

			// Recursively find AnimationPlayer and discover embedded clips
			var animPlayers = FindNodesOfType<AnimationPlayer>(AvatarGLB);
			if (animPlayers.Count > 0)
			{
				AnimPlayer = animPlayers[0];
				_glbAnimPlayer = AnimPlayer;

				// Discover exact embedded clip names by candidate patterns
				string FindClip(params string[] candidates)
				{
					foreach (var c in candidates)
						if (AnimPlayer.HasAnimation(c)) return c;
					return "";
				}

				_glbIdleClip = FindClip("Idle", "Idle 01", "Idling", "Standing 01", "Stand");
				_glbDeathClip = FindClip("Death 02", "Death 01", "Death");
				_glbWalkClip = FindClip("Walk", "Walk 01", "Walking");
				_glbRunClip = FindClip("Sprint", "Run", "Run 01", "Running");
				_glbJumpClip = FindClip("Jump", "Jump 01", "Falling", "Fall");
				_glbSitClip = FindClip("Sit", "Sit 01", "Sitting");
				_glbSprintLeftClip = FindClip("Sprint Left", "SprintLeft", "Run Left", "RunLeft");
				_glbSprintRightClip = FindClip("Sprint Right", "SprintRight", "Run Right", "RunRight");
				_glbJumpStartClip = FindClip("Jump Start", "JumpStart");
				_glbJumpLandClip = FindClip("Jump Land", "JumpLand", "Land");
				_glbWalkForwardLeftClip = FindClip("Walk Forward Left", "WalkForwardLeft");
				_glbWalkForwardRightClip = FindClip("Walk Forward Right", "WalkForwardRight");
				_glbWalkBackwardLeftClip = FindClip("Walk Backward Left", "WalkBackwardLeft");
				_glbWalkBackwardRightClip = FindClip("Walk Backward Right", "WalkBackwardRight");
				_glbStrafeLeftClip = FindClip("Strafe Left", "StrafeLeft");
				_glbStrafeRightClip = FindClip("Strafe Right", "StrafeRight");
				_glbToolIdleClip = FindClip("Fish Overhand Idle", "FishOverhandIdle", "Tool Idle", "ToolIdle");
				_glbIdleTalkingClip = FindClip("Idle Talking", "IdleTalking", "Talking", "Chat");

				// Force LoopMode.Linear on ALL locomotion/idle clips so none can ever freeze at the end
				foreach (var name in new[] { _glbIdleClip, _glbWalkClip, _glbRunClip, _glbSitClip, _glbSprintLeftClip, _glbSprintRightClip, _glbJumpClip, _glbStrafeLeftClip, _glbStrafeRightClip, _glbWalkForwardLeftClip, _glbWalkForwardRightClip, _glbWalkBackwardLeftClip, _glbWalkBackwardRightClip, _glbToolIdleClip, _glbIdleTalkingClip })
				{
					if (!string.IsNullOrEmpty(name) && AnimPlayer.HasAnimation(name))
					{
						var anim = AnimPlayer.GetAnimation(name);
						if (anim != null)
							anim.LoopMode = Animation.LoopModeEnum.Linear;
					}
				}

				// Strip mixamorigNeck/mixamorigHead tracks from every animation so head never warps;
				// head stays rigidly attached under mixamorigSpine2 and leans naturally with torso.
				StripNeckHeadTracks(AnimPlayer);

				// Cache right-arm hold rotations from Fish Overhand Idle track 0.0 so the
				// right arm stays raised holding the tool during Walk/Sprint/Jump.
				CacheRightArmIdleRotations();

				GD.Print($"[GSB Avatar] Scale=7.0, MappedClips: Idle={_glbIdleClip ?? "(none)"}, Sprint={_glbRunClip ?? "(none)"}, SprintLeft={_glbSprintLeftClip ?? "(none)"}, SprintRight={_glbSprintRightClip ?? "(none)"}, JumpStart={_glbJumpStartClip ?? "(none)"}, Jump={_glbJumpClip ?? "(none)"}, JumpLand={_glbJumpLandClip ?? "(none)"}, Sit={_glbSitClip ?? "(none)"}, StrafeL={_glbStrafeLeftClip ?? "(none)"}, StrafeR={_glbStrafeRightClip ?? "(none)"}");

				// Play idle if available
				if (!string.IsNullOrEmpty(_glbIdleClip))
				{
					AnimPlayer.Play(_glbIdleClip);
					_glbCurrentClip = _glbIdleClip;
				}
			}

			// Make Head (Surface_4) 100% rigid on mixamorigSpine2 so shoulder/arm skin weights
			// can never dent or warp the head during animations (e.g. jump arm swing).
			// mixamorigSpine2 is the upper-chest collar bone dead-center between the shoulders.
			if (HeadMeshInstance != null && Skeleton != null)
			{
				int spine2Idx = Skeleton.FindBone("mixamorigSpine2");
				if (spine2Idx >= 0)
				{
					var headAttach = new BoneAttachment3D { Name = "HeadRigidAttach", BoneName = "mixamorigSpine2" };
					headAttach.Scale = Vector3.One;
					Skeleton.AddChild(headAttach);

					// Detach from skin/skeleton so BBW32 shoulder weights stop denting the head
					HeadMeshInstance.Skin = null;
					HeadMeshInstance.Skeleton = new NodePath();
					HeadMeshInstance.Scale = Vector3.One;
					HeadMeshInstance.Rotation = Vector3.Zero;

					// Reparent under BoneAttachment3D for rigid head follow
					HeadMeshInstance.GetParent()?.RemoveChild(HeadMeshInstance);
					headAttach.AddChild(HeadMeshInstance);

					// Surface_4 mesh vertices already sit at model-space (0, 1.545..2.000, 0),
					// so mapping Vector3.Zero through spine2Rest.AffineInverse() places head
					// 100% dead-center on torso between shoulders.
					var spine2Rest = Skeleton.GetBoneGlobalRest(spine2Idx);
					HeadMeshInstance.Position = spine2Rest.AffineInverse().Origin;

					// Physical cylinder neck under head (without moving the head).
					// Connects bottom of head to top of torso, eliminating floating gap in back.
					var headAabb = HeadMeshInstance.GetAabb();
					var neckMesh = new MeshInstance3D { Name = "NeckMesh" };
					neckMesh.Mesh = new CylinderMesh
					{
						TopRadius = 0.135f,
						BottomRadius = 0.145f,
						Height = 0.18f,
						RadialSegments = 24
					};
					// The neck is skin only. It must not use the head material, or the face
					// decal would smudge down the front of the neck.
					neckMesh.MaterialOverride = _neckMat;
					neckMesh.Position = new Vector3(headAabb.GetCenter().X, headAabb.Position.Y - 0.05f, headAabb.GetCenter().Z);
					HeadMeshInstance.AddChild(neckMesh);
				}
			}

			// Hand pivots from glb skeleton bones
			if (Skeleton != null)
			{
				var leftHandBone = Skeleton.FindBone("mixamorigLeftHand");
				var rightHandBone = Skeleton.FindBone("mixamorigRightHand");
				if (leftHandBone >= 0)
				{
					LeftHandPivot = new Node3D { Name = "LeftHandPivot" };
					Skeleton.AddChild(LeftHandPivot);
					LeftHandPivot.Transform = Skeleton.GetBoneGlobalPose(leftHandBone);
				}
				if (rightHandBone >= 0)
				{
					RightHandPivot = new Node3D { Name = "RightHandPivot" };
					Skeleton.AddChild(RightHandPivot);
					RightHandPivot.Transform = Skeleton.GetBoneGlobalPose(rightHandBone);
				}
			}

			avatarGLBLoaded = true;
		}

		HeadMeshInstance ??= GDNode.GetNodeOrNull<MeshInstance3D>("Character/Poly/Skeleton3D/O_Head/Head");
		TorsoMeshInstance ??= GDNode.GetNodeOrNull<MeshInstance3D>("Character/Poly/Skeleton3D/O_UpperTorso/Torso");
		LeftArmMeshInstance ??= GDNode.GetNodeOrNull<MeshInstance3D>("Character/Poly/Skeleton3D/O_UpperArm_L/LeftArm");
		RightArmMeshInstance ??= GDNode.GetNodeOrNull<MeshInstance3D>("Character/Poly/Skeleton3D/O_UpperArm_R/RightArm");
		LeftLegMeshInstance ??= GDNode.GetNodeOrNull<MeshInstance3D>("Character/Poly/Skeleton3D/O_UpperLeg_L/LeftLeg");
		RightLegMeshInstance ??= GDNode.GetNodeOrNull<MeshInstance3D>("Character/Poly/Skeleton3D/O_UpperLeg_R/RightLeg");
		Pivot = GDNode.GetNode<Node3D>("Character/Poly");

		// Hide legacy static body parts (replaced by glb skinned surfaces)
		var oldSkel = GDNode.GetNodeOrNull<Skeleton3D>("Character/Poly/Skeleton3D");
		if (oldSkel != null)
		{
			foreach (Node child in oldSkel.GetChildren())
			{
				if (child is MeshInstance3D oldM3d && oldM3d != HeadMeshInstance && oldM3d != TorsoMeshInstance && oldM3d != LeftArmMeshInstance && oldM3d != RightArmMeshInstance && oldM3d != RightLegMeshInstance && oldM3d != LeftLegMeshInstance)
				{
					oldM3d.Visible = false;
				}
			}
		}

		// Permanently disable legacy mesh instances ONLY if AvatarGLB loaded successfully.
		// Safety fallback: if AvatarGLB failed to load, keep legacy meshes so character isn't invisible.
		if (avatarGLBLoaded && surfaceCount > 0)
		{
			var legacyPaths = new[]
			{
				"Character/Poly/Skeleton3D/O_Head/Head",
				"Character/Poly/Skeleton3D/O_UpperTorso/Torso",
				"Character/Poly/Skeleton3D/O_UpperArm_L/LeftArm",
				"Character/Poly/Skeleton3D/O_UpperArm_R/RightArm",
				"Character/Poly/Skeleton3D/O_UpperLeg_L/LeftLeg",
				"Character/Poly/Skeleton3D/O_UpperLeg_R/RightLeg",
				"Character/Poly/Skeleton3D/LeftHandPivot/LeftHandClawThumb",
				"Character/Poly/Skeleton3D/LeftHandPivot/LeftHandClawGripper",
				"Character/Poly/Skeleton3D/RightHandPivot/RightHandClawThumb",
				"Character/Poly/Skeleton3D/RightHandPivot/RightHandClawGripper"
			};
			foreach (var path in legacyPaths)
			{
				var m = GDNode.GetNodeOrNull<MeshInstance3D>(path);
				if (m != null)
				{
					m.Mesh = null;
					m.Visible = false;
				}
			}
		}

		LeftHandPivot = GDNode.GetNodeOrNull<Node3D>("Character/Poly/Skeleton3D/LeftHandPivot");
		RightHandPivot = GDNode.GetNodeOrNull<Node3D>("Character/Poly/Skeleton3D/RightHandPivot");

		LeftHandClawThumb = LeftHandPivot?.GetNodeOrNull<MeshInstance3D>("LeftHandClawThumb");
		LeftHandClawGripper = LeftHandPivot?.GetNodeOrNull<MeshInstance3D>("LeftHandClawGripper");
		RightHandClawThumb = RightHandPivot?.GetNodeOrNull<MeshInstance3D>("RightHandClawThumb");
		RightHandClawGripper = RightHandPivot?.GetNodeOrNull<MeshInstance3D>("RightHandClawGripper");

		if (LeftHandClawThumb != null) LeftHandClawThumb.MaterialOverride = _clawSkinMat;
		if (LeftHandClawGripper != null) LeftHandClawGripper.MaterialOverride = _clawSkinMat;
		if (RightHandClawThumb != null) RightHandClawThumb.MaterialOverride = _rightClawSkinMat;
		if (RightHandClawGripper != null) RightHandClawGripper.MaterialOverride = _rightClawSkinMat;

		// Ensure visible claw grippers exist under hand pivots (runtime-created BoxMesh/CapsuleMesh fallback)
		if (LeftHandPivot != null && LeftHandPivot.GetChildCount() == 0)
		{
			var leftThumb = new MeshInstance3D { Name = "LeftHandClawThumbRuntime", Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.06f, 0.18f) }, MaterialOverride = _clawSkinMat };
			leftThumb.Position = new Vector3(0, -0.04f, 0);
			LeftHandPivot.AddChild(leftThumb);
			var leftGripper = new MeshInstance3D { Name = "LeftHandClawGripperRuntime", Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.04f, 0.14f) }, MaterialOverride = _clawSkinMat };
			leftGripper.Position = new Vector3(0, 0.05f, 0);
			LeftHandPivot.AddChild(leftGripper);
		}
		if (RightHandPivot != null && RightHandPivot.GetChildCount() == 0)
		{
			var rightThumb = new MeshInstance3D { Name = "RightHandClawThumbRuntime", Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.06f, 0.18f) }, MaterialOverride = _rightClawSkinMat };
			rightThumb.Position = new Vector3(0, 0.04f, 0);
			RightHandPivot.AddChild(rightThumb);
			var rightGripper = new MeshInstance3D { Name = "RightHandClawGripperRuntime", Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.04f, 0.14f) }, MaterialOverride = _rightClawSkinMat };
			rightGripper.Position = new Vector3(0, -0.05f, 0);
			RightHandPivot.AddChild(rightGripper);
		}

		Pivot.Scale = NodeSize;

		if (HeadMeshInstance != null) HeadMeshInstance.MaterialOverride = _headMat;
		// The head is bound after the face setter ran, so make sure the default face texture
		// is on the material whenever no face asset was applied.
		if (_faceImage == null) _headMat.SetShaderParameter(_albedoTexParam, _defaultFace);
		// Project the face flat onto the front of the head.
		ApplyFaceDecal();
		if (TorsoMeshInstance != null) TorsoMeshInstance.MaterialOverride = _torsoMat;
		if (TorsoMeshInstance != null && TorsoMeshInstance.Mesh != null)
			TorsoMeshInstance.SetSurfaceOverrideMaterial(0, _torsoMat);
		if (LeftArmMeshInstance != null) LeftArmMeshInstance.MaterialOverride = _leftArmMat;
		if (LeftArmMeshInstance != null && LeftArmMeshInstance.Mesh != null)
			LeftArmMeshInstance.SetSurfaceOverrideMaterial(0, _leftArmMat);
		if (RightArmMeshInstance != null) RightArmMeshInstance.MaterialOverride = _rightArmMat;
		if (RightArmMeshInstance != null && RightArmMeshInstance.Mesh != null)
			RightArmMeshInstance.SetSurfaceOverrideMaterial(0, _rightArmMat);
		if (LeftLegMeshInstance != null) LeftLegMeshInstance.MaterialOverride = _leftLegMat;
		if (RightLegMeshInstance != null) RightLegMeshInstance.MaterialOverride = _rightLegMat;

		// Ensure claw surfaces (Surface_6, Surface_7, Surface_9, Surface_10) stay warm skin color
		// and never receive arm/torso materials. Surface 0 of each arm mesh is the arm itself;
		// surfaces 1+ are claws. SetSurfaceOverrideMaterial takes precedence over MaterialOverride.
		ApplyClawSkinMaterials();

		// Harden skinned-mesh culling so animated limb parts don't pop/disappear at camera angles.
		HardenedAvatarMeshes();

		// Remap clothing UVs on Shirt/Pants surfaces. Sets per-direction panel uniforms (offset/scale)
		// on each limb's material so the shader samples the correct sub-panel of the 1024x1024 template.
		// Does NOT rewrite mesh UV arrays; relies on the GLB's per-limb UV convention matching the panel rects.
		RemapClothingUVs();

		AnimTree = GDNode.GetNode<AnimationTree>("AnimationTree");
		AnimTree.Active = false;

		if (!Globals.IsHeadless && Root?.SessionType != World.SessionTypeEnum.Renderer)
		{
			AnimTree.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
			_screenNotifier = new() { Aabb = new Aabb(new Vector3(-3, -3.5f, -3), new Vector3(6, 9, 6)) };
			_screenNotifier.ScreenEntered += () => _isOnScreen = true;
			_screenNotifier.ScreenExited += () => _isOnScreen = false;
			GDNode.AddChild(_screenNotifier, @internal: Node.InternalMode.Back);
		}

		base.Init();
		SetProcess(true);

		_lastWorldPos = GDNode3D != null ? GDNode3D.GlobalPosition : (AvatarGLB != null ? AvatarGLB.GlobalPosition : Vector3.Zero);
		LoadAnimSpeedConfig();
		// Diagnostic: log AvatarGLB state
		if (AvatarGLB != null)
		{
			var ap = FindNodesOfType<AnimationPlayer>(AvatarGLB).FirstOrDefault();
			var animName = ap?.CurrentAnimation ?? "(none)";
			var animCount = ap != null ? 1 : 0;
			surfaceCount = FindNodesOfType<MeshInstance3D>(AvatarGLB).Count;
			GD.Print($"[GoScriptBuildModel] AvatarGLB: visible={AvatarGLB.Visible} scale={AvatarGLB.Scale} pos={AvatarGLB.Position} surfaces={surfaceCount} animations={animCount} playing={animName}");
		}
		else
		{
			GD.Print("[GoScriptBuildModel] AvatarGLB: NOT FOUND");
		}

		GD.Print("[GoScriptBuildModel] Spawned GSB Avatar successfully!");
	}

	public override void PreDelete()
	{
		// Free helper
		_helper?.QueueFree();

		// Free materials
		_headMat.Dispose();
		foreach (ShaderMaterial mat in LimbMats)
		{
			mat.Dispose();
		}

		foreach (Dynamic dyn in _attachmentEnumToDyn.Values)
		{
			dyn.DeletedAsChild = true;
			dyn.DeleteNow();
		}
		_attachmentEnumToDyn.Clear();

		base.PreDelete();
	}

	public override Node CreateGDNode()
	{
		return Globals.LoadNetworkedObjectScene(ClassName)!;
	}

	public override void EnterTree()
	{
		if (Parent is Physical phy)
		{
			_oldPhyParent = phy;

			// Configure default collision shape for GoScriptBuildModel
			CollisionPivot = new()
			{
				Scale = NodeSize
			};
			CollisionShape = new()
			{
				Shape = _collisionBox
			};
			Physical.SetRemoteLinkOffset(CollisionShape, new(0, 3f - 0.1f, 0));
			Physical.SetRemoteLinkTarget(CollisionShape, CollisionPivot);
			GDNode.AddChild(CollisionPivot);
			CollisionPivot.Position = new(0, -3f, 0);

			HeadCollisionShape = new()
			{
				Shape = _headCollisionBox
			};
			Physical.SetRemoteLinkOffset(HeadCollisionShape, new(0, HeadCollisionOffsetY, 0));
			Physical.SetRemoteLinkTarget(HeadCollisionShape, CollisionPivot);

			phy.GDNode.AddChild(CollisionShape);
			phy.AddCollisionShape(CollisionShape);
			phy.GDNode.AddChild(HeadCollisionShape);
			phy.AddCollisionShape(HeadCollisionShape);
			phy.UpdateCollision();
		}
		base.EnterTree();
	}

	public override void ExitTree()
	{
		if (_oldPhyParent != null)
		{
			_oldPhyParent.RemoveCollisionShape(CollisionShape!);
			if (HeadCollisionShape != null)
			{
				_oldPhyParent.RemoveCollisionShape(HeadCollisionShape);
				if (Node.IsInstanceValid(HeadCollisionShape)) HeadCollisionShape.QueueFree();
			}
			if (Node.IsInstanceValid(CollisionPivot))
			{
				CollisionPivot.QueueFree();
			}

			CollisionPivot = null;
			CollisionShape = null;
			HeadCollisionShape = null;
		}
		base.ExitTree();
	}

	public override async void Ready()
	{
		if (Root == null)
		{
			// Create default character on null root (eg. loading screens/mobile)
			Animator = New<Animator>();
			Animator.Name = "Animator";
			Animator.Parent = this;
		}

		Animator = await WaitChild<Animator>("Animator", 5);

		if (Animator == null) return;

		AnimTree.AdvanceExpressionBaseNode = _helper.GetPath();

		Animator.SetNetworkAuthority(NetworkAuthority);

		Animator.AnimationTree = AnimTree;
		Animator.AnimatorInit();
		Animator.ImportAnimationRaw("emote_dance", "Dance");
		Animator.ImportAnimationRaw("emote_sit", "Sit 01");
		Animator.ImportAnimationRaw("emote_agree", "Agree");

		Animator.ImportOneShotAnimationRaw("emote_agree", "Agree");
		Animator.ImportOneShotAnimationRaw("eat", "Consume", true);
		Animator.ImportOneShotAnimationRaw("drink", "Drink", true);
	}

	internal override void OnNodeSizeChanged(Vector3 newSize)
	{
		Pivot?.Scale = newSize;
		CollisionPivot?.Scale = newSize;
		base.OnNodeSizeChanged(newSize);
	}

	public override void Process(double delta)
	{
		base.Process(delta);

		if (_updateClothDirty)
		{
			_updateClothDirty = false;
			UpdateClothMaterials();
		}

		if (_screenNotifier != null && (IsHidden || !_isOnScreen))
		{
			_skippedAnimTime += delta;
			return;
		}

		delta += Mathf.Min(_skippedAnimTime, 5.0);
		_skippedAnimTime = 0;

		// Auto-detect equipped tool from parent Player/NPC so pressing "1" in hotbar
		// sets isHoldingTool without relying on external SetHoldingTool() calls.
		if (Parent is NPC npcParent)
		{
			bool toolEquipped = npcParent.HoldingTool != null;
			if (toolEquipped != _isHoldingTool)
				SetHoldingTool(toolEquipped);
		}

		// Decrement locomotion hold timer to prevent rapid clip-switch flicker
		if (_locomotionHoldTimer > 0f)
			_locomotionHoldTimer -= (float)delta;

		foreach (KeyValuePair<string, float> kvp in _blendTargets)
		{
			string propName = kvp.Key;
			float target = kvp.Value;

			if (!_blendParamNames.TryGetValue(propName, out StringName? paramName))
			{
				paramName = propName;
				_blendParamNames[propName] = paramName;
			}

			float rawCurrent = (float)AnimTree.Get(paramName);
			float current = rawCurrent;

			if (!float.IsFinite(current)) current = 0f;

			float targetBlendSpeed = BlendSpeed;
			float newValue;

			if (propName.Contains("Look"))
			{
				targetBlendSpeed = LookBlendSpeed;

				newValue = Mathf.Lerp(current, target, MathUtils.ExpDecay((float)delta, targetBlendSpeed));
			}
			else
			{
				newValue = Mathf.MoveToward(current, target, (float)delta * targetBlendSpeed);
			}
			if (newValue == rawCurrent) continue;
			AnimTree.Set(paramName, newValue);
		}

		if (_screenNotifier != null && AnimTree.Active)
		{
			AnimTree.Advance(delta);
		}

		// Claw-clamping hands: interpolate clamp amount and rotate hand pivots
		if (LeftHandPivot != null || RightHandPivot != null)
		{
			_handClampCurrent = Mathf.Lerp(_handClampCurrent, _handClampTarget, (float)delta * HandClampSpeed);
			if (Mathf.IsEqualApprox(_handClampCurrent, _handClampTarget, 0.001f))
				_handClampCurrent = _handClampTarget;

			float clampAngle = _handClampCurrent * 45f; // 0 to 45 degrees curl
			if (LeftHandPivot != null)
				LeftHandPivot.Rotation = new Vector3(0, 0, Mathf.DegToRad(clampAngle));
			if (RightHandPivot != null)
				RightHandPivot.Rotation = new Vector3(0, 0, -Mathf.DegToRad(clampAngle)); // mirrored
		}

		// Drive glb AnimationPlayer from movement state with crossfade
		if (_glbAnimPlayer != null && _glbAnimPlayer.IsInsideTree() && !_deathPlaying && Animator?.IsDirectAnimationPlaying != true)
		{
			string? targetClip = null;

			// GDNode3D is Node3D, not CharacterBody3D, so use CurrentState for grounded
			bool isGrounded = CurrentState != CharacterModelStateEnum.Jumping;
			bool isJumping = !isGrounded && CurrentState == CharacterModelStateEnum.Jumping;

			// Compute horizontal movement speed from GDNode3D GlobalPosition delta
			// (GDNode3D is the CharacterBody3D root that actually moves when walking;
			// AvatarGLB is a child whose local position may stay zero while parent drives motion)
			Vector3 horizVel = Vector3.Zero;
			if (GDNode3D != null && GDNode3D.IsInsideTree())
			{
				Vector3 worldDelta = GDNode3D.GlobalPosition - _lastWorldPos;
				_lastWorldPos = GDNode3D.GlobalPosition;
				Vector3 rawHorizVel = new Vector3(worldDelta.X, 0f, worldDelta.Z) / Mathf.Max((float)delta, 0.0001f);
				_smoothedHorizVel = _smoothedHorizVel.Lerp(rawHorizVel, 0.35f);
				horizVel = _smoothedHorizVel;
			}
			float speed = horizVel.Length();
			Vector3 localVel = GDNode3D != null ? GDNode3D.GlobalTransform.Basis.Inverse() * horizVel : Vector3.Zero;

			// Compute turn rate for lean
			float currentYaw = GDNode3D?.RotationDegrees.Y ?? _lastYaw;
			float yawDelta = currentYaw - _lastYaw;
			while (yawDelta > 180f) yawDelta -= 360f;
			while (yawDelta < -180f) yawDelta += 360f;
			_lastYaw = currentYaw;
			float turnRate = yawDelta / (float)Math.Max(delta, 0.001);

			// 1. Sit (highest priority when seated)
			if (_isSitting && !string.IsNullOrEmpty(_glbSitClip))
			{
				targetClip = _glbSitClip;
			}
			// 2. Airborne jump sequence: Jump Start -> Jump -> Jump Land
			else if (isJumping)
			{
				if (!_wasJumping)
				{
					// Just took off
					targetClip = _glbJumpStartClip ?? _glbJumpClip;
				}
				else
				{
					// Mid-air: if Jump Start finished, switch to looping Jump
					if (!string.IsNullOrEmpty(_glbJumpStartClip) && _glbCurrentClip == _glbJumpStartClip && !_glbAnimPlayer.IsPlaying())
					{
						targetClip = _glbJumpClip;
					}
					else
					{
						targetClip = _glbJumpClip;
					}
				}
			}
			else if (_wasJumping && isGrounded)
			{
				// Just landed: play Jump Land briefly, then return to locomotion
				_jumpLandTimer = 0.22f;
				targetClip = _glbJumpLandClip ?? _glbIdleClip;
			}
			_wasJumping = isJumping;

			// 3. Landing timer (guaranteed to exit after 0.22s)
			if (targetClip == null && _jumpLandTimer > 0)
			{
				targetClip = _glbJumpLandClip ?? _glbIdleClip;
				_jumpLandTimer -= (float)delta;
				if (_jumpLandTimer <= 0) _jumpLandTimer = 0;
			}

			// 4. Ground locomotion: Idle when still, Walk normally, Sprint ONLY when holding Shift
			if (targetClip == null && isGrounded && !_isSitting)
			{
				if (speed < 0.6f)
				{
					// Standing still: tool idle / idle talking / normal idle
					_voiceCooldown = Mathf.Max(0f, _voiceCooldown - (float)delta);
					_chatCooldown = Mathf.Max(0f, _chatCooldown - (float)delta);
					bool voiceActive = _voiceCooldown > 0f;
					bool chatRecent = _chatCooldown > 0f;

					if (_isHoldingTool && !string.IsNullOrEmpty(_glbToolIdleClip))
					{
						targetClip = _glbToolIdleClip;
					}
					else if ((voiceActive || chatRecent) && !string.IsNullOrEmpty(_glbIdleTalkingClip))
					{
						targetClip = _glbIdleTalkingClip;
					}
					else
					{
						targetClip = _glbIdleClip;
					}
				}
				else if (Input.IsKeyPressed(Key.Shift))
				{
					// Moving + Shift held -> Sprint
					targetClip = _glbRunClip ?? _glbIdleClip;
				}
				else if (localVel.Z > 0f)
				{
					// Moving backward (+Z local) without Shift -> Walk Backward
					targetClip = _glbWalkClip ?? _glbIdleClip;
				}
				else
				{
					// Moving forward/turning without Shift -> Walk
					targetClip = _glbWalkClip ?? _glbRunClip ?? _glbIdleClip;
				}
			}

			// During hold timer, keep current clip playing (prevents Sprint <-> Idle twitch)
			if (targetClip == null && _locomotionHoldTimer > 0f)
				targetClip = _glbCurrentClip;
			else if (targetClip == null && !string.IsNullOrEmpty(_glbIdleClip))
				targetClip = _glbIdleClip;

			// Only Play when clip changes OR not playing AND hold timer expired (prevents sticking/freezing/twitching)
			if (targetClip != null && (_glbCurrentClip != targetClip || !_glbAnimPlayer.IsPlaying()))
			{
				if (_locomotionHoldTimer <= 0f)
				{
					_glbAnimPlayer.Play(targetClip, 0.12);
					_glbCurrentClip = targetClip;
					_locomotionHoldTimer = 0.18f;
				}
			}

			// Right-arm tool hold override: when holding tool and moving/airborne,
			// Walk/Sprint/Jump animate legs/torso/left arm normally but right arm
			// stays raised holding the tool (Fish Overhand Idle pose).
			if (_isHoldingTool && Skeleton != null && _rightArmIdleRotations.Count > 0 &&
				(speed >= 0.6f || !isGrounded))
			{
				foreach (var kvp in _rightArmIdleRotations)
				{
					int boneIdx = Skeleton.FindBone(kvp.Key);
					if (boneIdx >= 0)
						Skeleton.SetBonePoseRotation(boneIdx, kvp.Value);
				}
			}

			// Throttled debug log once per second when moving to verify Sprint/Walk Backward triggers
			if (speed > 0.5f)
			{
				_debugLogTimer += (float)delta;
				if (_debugLogTimer >= 1.0f)
				{
					_debugLogTimer = 0f;
					GD.Print($"[GSB Anim] speed={speed:F2}, grounded={isGrounded}, clip={_glbCurrentClip ?? "(none)"}, localVel=({localVel.X:F2},{localVel.Y:F2},{localVel.Z:F2})");
				}
			}
			else
			{
				_debugLogTimer = 0f;
			}

			// Footsteps and landings for every character (proprietary).
			GoScriptBuild.Audio.CharacterFootsteps.Animate(this, isGrounded, speed, _glbCurrentClip, _glbWalkClip,
				_glbRunClip, _glbSprintLeftClip, _glbSprintRightClip, Animator?.IsDirectAnimationPlaying == true);

			// Sync animation playback speed (SpeedScale) to real player ground speed via config.
			// Walk/Sprint scale proportionally to horizSpeed so footstep stride matches actual movement (no foot sliding).
			if (_glbAnimPlayer != null && _glbAnimPlayer.IsInsideTree() && !string.IsNullOrEmpty(_glbCurrentClip) && Animator?.IsDirectAnimationPlaying != true)
			{
				string current = _glbCurrentClip;
				if (current == _glbWalkClip)
				{
					_glbAnimPlayer.SpeedScale = Mathf.Clamp(speed / _animConfig.WalkReferenceSpeed, _animConfig.WalkMinSpeedScale, _animConfig.WalkMaxSpeedScale);
				}
				else if (current == _glbRunClip || current == _glbSprintLeftClip || current == _glbSprintRightClip)
				{
					_glbAnimPlayer.SpeedScale = Mathf.Clamp(speed / _animConfig.SprintReferenceSpeed, _animConfig.SprintMinSpeedScale, _animConfig.SprintMaxSpeedScale);
				}
				else if (current == _glbIdleClip)
				{
					_glbAnimPlayer.SpeedScale = _animConfig.IdleSpeedScale;
				}
				else if (current == _glbToolIdleClip || current == _glbIdleTalkingClip)
				{
					_glbAnimPlayer.SpeedScale = _animConfig.IdleSpeedScale;
				}
				else if (current == _glbJumpClip || current == _glbJumpStartClip || current == _glbJumpLandClip)
				{
					_glbAnimPlayer.SpeedScale = _animConfig.JumpSpeedScale;
				}
			}

			// Apply dynamic torso/root roll lean (±8°) when turning left or right while moving
			if (speed >= 0.35f && Mathf.Abs(turnRate) > 0.5f)
			{
				float leanRad = Mathf.Clamp(turnRate * 0.14f, -0.14f, 0.14f);
				_targetLeanZ = Mathf.Lerp(_targetLeanZ, leanRad, (float)delta * 10f);
			}
			else
			{
				_targetLeanZ = Mathf.Lerp(_targetLeanZ, 0f, (float)delta * 10f);
			}

			if (AvatarGLB != null)
				AvatarGLB.Rotation = new Vector3(0, AvatarGLB.Rotation.Y, _targetLeanZ);
		}
	}

	private void LoadAnimSpeedConfig()
	{
		_animConfig = new AnimSpeedConfig();
		string[] paths = {
			"res://assets/goscriptbuild/avatar/avatar_anim_config.json",
			"user://avatar_anim_config.json"
		};
		foreach (var path in paths)
		{
			if (!FileAccess.FileExists(path)) continue;
			try
			{
				using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
				long len = (long)f.GetLength();
				byte[] data = f.GetBuffer(len);
				string json = System.Text.Encoding.UTF8.GetString(data);
				var parseResult = Json.ParseString(string.Join('\n', json.Split('\n').Where(line => !line.TrimStart().StartsWith("//"))));
				if (parseResult.VariantType == Variant.Type.Dictionary)
				{
					var dict = parseResult.AsGodotDictionary().ToDictionary(kv => kv.Key.AsString(), kv => kv.Value.AsSingle());
					if (dict.ContainsKey("WalkReferenceSpeed")) _animConfig.WalkReferenceSpeed = System.Convert.ToSingle(dict["WalkReferenceSpeed"]);
					if (dict.ContainsKey("WalkMinSpeedScale")) _animConfig.WalkMinSpeedScale = System.Convert.ToSingle(dict["WalkMinSpeedScale"]);
					if (dict.ContainsKey("WalkMaxSpeedScale")) _animConfig.WalkMaxSpeedScale = System.Convert.ToSingle(dict["WalkMaxSpeedScale"]);
					if (dict.ContainsKey("SprintReferenceSpeed")) _animConfig.SprintReferenceSpeed = System.Convert.ToSingle(dict["SprintReferenceSpeed"]);
					if (dict.ContainsKey("SprintMinSpeedScale")) _animConfig.SprintMinSpeedScale = System.Convert.ToSingle(dict["SprintMinSpeedScale"]);
					if (dict.ContainsKey("SprintMaxSpeedScale")) _animConfig.SprintMaxSpeedScale = System.Convert.ToSingle(dict["SprintMaxSpeedScale"]);
					if (dict.ContainsKey("IdleSpeedScale")) _animConfig.IdleSpeedScale = System.Convert.ToSingle(dict["IdleSpeedScale"]);
					if (dict.ContainsKey("JumpSpeedScale")) _animConfig.JumpSpeedScale = System.Convert.ToSingle(dict["JumpSpeedScale"]);
					GD.Print($"[GSB Anim] Loaded anim speed config from {path}");
				}
			}
			catch (Exception e)
			{
				GD.PushWarning($"[GSB Anim] Failed to load anim config from {path}: {e.Message}");
			}
		}
	}

	/// <summary>Called externally when the player equips/unequips a tool.</summary>
	public void SetHoldingTool(bool holding)
	{
		_isHoldingTool = holding;
	}

	/// <summary>Called externally when microphone voice becomes active/inactive.</summary>
	public void SetVoiceActive(bool active)
	{
		_voiceCooldown = active ? 2.5f : 0f;
	}

	/// <summary>Called externally when the player sends a chat message.</summary>
	public void OnChatMessageSent()
	{
		_chatCooldown = 2.5f;
	}

	// Pixel coordinates on the 585x559 designer sheet, not the private GPU atlas.
	private static Rect2I Panel(int x, int y, int w, int h) => new(x, y, w, h);

	// Shirt panels on the 585x559 GSB shirt map (x, y, w, h in pixels).
	// The map is drawn by tools/make_clothing_templates.py from these same numbers.
	private static readonly Dictionary<string, Rect2I> _shirtPanels = new()
	{
		// Torso
		["Torso.Top"]   = Panel(231, 8, 128, 64),
		["Torso.Right"] = Panel(165, 74, 64, 128),
		["Torso.Front"] = Panel(231, 74, 128, 128),
		["Torso.Left"]  = Panel(361, 74, 64, 128),
		["Torso.Back"]  = Panel(427, 74, 128, 128),
		["Torso.Bottom"]= Panel(231, 204, 128, 64),
		// Right arm (left half of the sheet)
		["RightArm.Top"]   = Panel(217, 289, 64, 64),
		["RightArm.Left"]  = Panel(19, 355, 64, 128),
		["RightArm.Back"]  = Panel(85, 355, 64, 128),
		["RightArm.Right"] = Panel(151, 355, 64, 128),
		["RightArm.Front"] = Panel(217, 355, 64, 128),
		["RightArm.Bottom"]= Panel(217, 485, 64, 64),
		// Left arm (right half of the sheet)
		["LeftArm.Top"]   = Panel(308, 289, 64, 64),
		["LeftArm.Front"] = Panel(308, 355, 64, 128),
		["LeftArm.Left"]  = Panel(374, 355, 64, 128),
		["LeftArm.Back"]  = Panel(440, 355, 64, 128),
		["LeftArm.Right"] = Panel(506, 355, 64, 128),
		["LeftArm.Bottom"]= Panel(308, 485, 64, 64),
	};
	// The pants sheet only paints the two legs.
	private static readonly Dictionary<string, Rect2I> _pantsPanels = new()
	{
		["RightLeg.Top"]   = Panel(217, 289, 64, 64),
		["RightLeg.Left"]  = Panel(19, 355, 64, 128),
		["RightLeg.Back"]  = Panel(85, 355, 64, 128),
		["RightLeg.Right"] = Panel(151, 355, 64, 128),
		["RightLeg.Front"] = Panel(217, 355, 64, 128),
		["RightLeg.Bottom"]= Panel(217, 485, 64, 64),
		["LeftLeg.Top"]   = Panel(308, 289, 64, 64),
		["LeftLeg.Front"] = Panel(308, 355, 64, 128),
		["LeftLeg.Left"]  = Panel(374, 355, 64, 128),
		["LeftLeg.Back"]  = Panel(440, 355, 64, 128),
		["LeftLeg.Right"] = Panel(506, 355, 64, 128),
		["LeftLeg.Bottom"]= Panel(308, 485, 64, 64),
	};

	// When true, the shader samples albedo_texture at the mesh UV directly (hats and the head face).
	private static readonly StringName _useUVClothingParam = "use_uv_clothing";
	private static readonly StringName _facePlanarParam = "face_planar";

	// Six faces per row. The 32px guard survives through the extra mip of the 2x atlas in limb.gdshader.
	private const int Cell = 320, Guard = 32, AtlasWidth = Cell * 6, AtlasHeight = Cell * 3;
	private static Vector2I PanelOrigin(string key)
	{
		int row = key.StartsWith("Torso", StringComparison.Ordinal) ? 0 : key.StartsWith("Right", StringComparison.Ordinal) ? 1 : 2;
		int column = key.Split('.')[1] switch { "Front" => 0, "Back" => 1, "Left" => 2, "Right" => 3, "Top" => 4, "Bottom" => 5, _ => throw new ArgumentException(nameof(key)) };
		return new(column * Cell + Guard, row * Cell + Guard);
	}


	private static readonly StringName _faceMinParam = "face_min";
	private static readonly StringName _faceMaxParam = "face_max";

	/// <summary>
	/// A face PNG is a square picture of a face. The head UVs wrap the whole head,
	/// which spread the picture around the cylinder. This tells limb.gdshader to
	/// project the face flat onto the front of the head instead, so the default face
	/// and every uploaded face sit centred and upright.
	/// </summary>
	private void ApplyFaceDecal()
	{
		_headMat.SetShaderParameter(_facePlanarParam, true);
		if (HeadMeshInstance?.Mesh == null) return;
		Aabb box = HeadMeshInstance.Mesh.GetAabb();
		_headMat.SetShaderParameter(_faceMinParam, box.Position);
		_headMat.SetShaderParameter(_faceMaxParam, box.End);
	}

	// Never infer a gutter from alpha: transparent artwork belongs to its own face.
	public static class ClothingAtlas
	{
	// `rgba` is the 1170 x 1118 sheet (2x the logical 585 x 559 layout).
	public static byte[] Pack(byte[] rgba, IReadOnlyDictionary<string, Rect2I> panels)
	{
		var source = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(rgba.AsSpan());
		byte[] data = new byte[AtlasWidth * AtlasHeight * 4];
		var pixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(data.AsSpan());
		foreach (var (key, rect) in panels)
		{
			var origin = PanelOrigin(key);
			int sx0 = rect.Position.X * ClothingScale, sy0 = rect.Position.Y * ClothingScale;
			int w = rect.Size.X * ClothingScale, h = rect.Size.Y * ClothingScale;
			for (int y = -Guard; y < h + Guard; y++)
			{
				int sy = sy0 + Math.Clamp(y, 0, h - 1);
				var src = source.Slice(sy * ClothingSheetWidth + sx0, w);
				var dst = pixels.Slice((origin.Y + y) * AtlasWidth + origin.X - Guard, src.Length + Guard * 2);
				dst[..Guard].Fill(src[0]);
				src.CopyTo(dst[Guard..]);
				dst[^Guard..].Fill(src[^1]);
			}
		}
		return data;
	}
	}

	// ---- Clothing panel UV bake -------------------------------------------------
	// Godot applies the skeleton pose to VERTEX and NORMAL BEFORE the shader's vertex()
	// runs (see the Godot forum thread "Getting Local Vertex Position before Skinning
	// Deformation": "VERTEX is already skinned at this point"). So a clothing UV built in
	// the shader from VERTEX slid over the body as soon as an animation played, and the
	// "GSB" word walked off the shirt.
	// The panel UV is now baked once, from the rest pose, into the mesh UV2 channel.
	// UV2 is a per-vertex attribute: no bone can move it, so the map stays still.
	// One triangle uses ONE panel. The panels on the 585x559 map are separated by empty
	// space. If the three vertices of a triangle picked different panels (about 19% of the
	// arm and torso triangles did), UV2 interpolated across that empty space and the skin
	// showed through as holes along every seam. So the mesh is split per triangle and all
	// three corners get their UV from the triangle's own panel.
	// The importer may reorder triangles and split vertices. Match rest positions
	// at the website's millimetre precision, retaining a UV per triangle corner.
	private sealed class LegacyAtlas
	{
		private readonly Dictionary<(Vector3I, Vector3I, Vector3I), Vector2> _corners = new();
		private readonly HashSet<Vector3I> _positions = [];

		private static (Vector3I, Vector3I, Vector3I) Key(Vector3I a, Vector3I b, Vector3I c)
			=> b < c ? (a, b, c) : (a, c, b);

		public static Dictionary<string, LegacyAtlas> Load()
		{
			Dictionary<string, LegacyAtlas> parts = new(StringComparer.OrdinalIgnoreCase);
			using var stream = typeof(GoScriptBuildModel).Assembly.GetManifestResourceStream("legacy.uvmap");
			if (stream == null) return parts;
			using var reader = new System.IO.BinaryReader(stream);
			while (stream.Position < stream.Length)
			{
				LegacyAtlas atlas = new();
				parts.Add(reader.ReadString(), atlas);
				int count = reader.ReadInt32();
				Vector3I[] p = new Vector3I[3];
				Vector2[] uv = new Vector2[3];
				for (int i = 0; i < count; i += 3)
				{
					for (int j = 0; j < 3; j++)
					{
						p[j] = new(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16());
						atlas._positions.Add(p[j]);
						uv[j] = new(reader.ReadUInt16() / 65535f, reader.ReadUInt16() / 65535f);
					}
					for (int j = 0; j < 3; j++) atlas._corners[Key(p[j], p[(j+1)%3], p[(j+2)%3])] = uv[j];
				}
			}
			return parts;
		}

		private Vector3I Match(Vector3 vertex)
		{
			Vector3 mm = vertex * 1000;
			var key = (Vector3I)mm.Round();
			if (_positions.Contains(key)) return key;
			// Allow a one-unit rounding difference after Godot vertex compression.
			float best = 3;
			foreach (var candidate in _positions)
			{
				float d = mm.DistanceSquaredTo(candidate);
				if (d < best) { best = d; key = candidate; }
			}
			return key;
		}

		public Vector2[]? Bake(Vector3[] verts, int[] order, string part)
		{
			var positions = Array.ConvertAll(verts, Match);
			Vector2[] uv = new Vector2[order.Length];
			int missing = 0;
			for (int t = 0; t < order.Length; t += 3)
			{
				for (int j = 0; j < 3; j++)
				{
					var key = Key(positions[order[t+j]], positions[order[t+(j+1)%3]], positions[order[t+(j+2)%3]]);
					if (!_corners.TryGetValue(key, out uv[t+j])) missing++;
				}
			}
			if (missing == 0) return uv;
			GD.PushWarning($"[GSB Avatar] {part}: {missing}/{order.Length} atlas corners unmatched");
			return null;
		}
	}

	private static readonly Lazy<Dictionary<string, LegacyAtlas>> LegacyMaps = new(LegacyAtlas.Load);

	private static Godot.Mesh ClothPanelMesh(Godot.Mesh? source, string partPrefix)
	{
		if (source is not Godot.ArrayMesh src || src.GetBlendShapeCount() > 0) return source!;

		// The baked mesh is stored on the source mesh itself, so it is built once per
		// source and freed with it (no id table, no leak, no id reuse mismatch).
		StringName metaKey = "gsb_cloth_uv2_" + partPrefix;
		if (src.HasMeta(metaKey) && src.GetMeta(metaKey).As<Godot.ArrayMesh>() is Godot.ArrayMesh cached && GodotObject.IsInstanceValid(cached))
			return cached;
		// Already baked (RemapClothingUVs also runs after a clothing change).
		if (src.HasMeta("gsb_cloth_done_" + partPrefix)) return src;

		Godot.ArrayMesh built = new();
		for (int s = 0; s < src.GetSurfaceCount(); s++)
		{
			Godot.Collections.Array arrays = src.SurfaceGetArrays(s);
			Godot.Mesh.PrimitiveType prim = src.SurfaceGetPrimitiveType(s);
			if (prim != Godot.Mesh.PrimitiveType.Triangles || arrays.Count <= (int)Godot.Mesh.ArrayType.Normal)
			{
				built.AddSurfaceFromArrays(prim, arrays);
				continue;
			}

			Vector3[] verts = arrays[(int)Godot.Mesh.ArrayType.Vertex].AsVector3Array();
			Vector3[] norms = arrays[(int)Godot.Mesh.ArrayType.Normal].AsVector3Array();
			if (verts.Length == 0 || norms.Length != verts.Length)
			{
				built.AddSurfaceFromArrays(prim, arrays);
				continue;
			}

			// Rest-pose bounds of this part, the same bounds the shader used before.
			Vector3 min = verts[0], max = verts[0];
			foreach (Vector3 v in verts)
			{
				min = new(Mathf.Min(min.X, v.X), Mathf.Min(min.Y, v.Y), Mathf.Min(min.Z, v.Z));
				max = new(Mathf.Max(max.X, v.X), Mathf.Max(max.Y, v.Y), Mathf.Max(max.Z, v.Z));
			}

			int[] index = arrays.Count > (int)Godot.Mesh.ArrayType.Index
				? arrays[(int)Godot.Mesh.ArrayType.Index].AsInt32Array()
				: [];
			int[] order;
			if (index.Length >= 3)
			{
				order = index;
			}
			else
			{
				order = new int[verts.Length];
				for (int i = 0; i < order.Length; i++) order[i] = i;
			}

			// Split every attribute so each triangle corner has its own vertex.
			Godot.Collections.Array expanded = SplitPerTriangle(arrays, order, verts.Length);
			Vector2[] uv2 = new Vector2[order.Length];
			string dir = "Front";
			for (int k = 0; k + 2 < order.Length; k += 3)
			{
				// Match CharacterPreview's geometric normal, accounting for Godot winding.
				var a = verts[order[k]];
				var normal = (verts[order[k + 1]] - a).Cross(verts[order[k + 2]] - a);
				var outward = norms[order[k]] + norms[order[k + 1]] + norms[order[k + 2]];
				dir = PanelDir(normal.Dot(outward) < 0 ? -normal : normal);
				for (int c = 0; c < 3; c++)
					uv2[k + c] = ClothPanelUv(partPrefix, verts[order[k + c]], dir, min, max);
			}

			if (expanded.Count <= (int)Godot.Mesh.ArrayType.TexUV2)
				expanded.Resize((int)Godot.Mesh.ArrayType.TexUV2 + 1);
			expanded[(int)Godot.Mesh.ArrayType.TexUV2] = uv2;
			if (LegacyMaps.Value.TryGetValue(partPrefix, out var atlas) && atlas.Bake(verts, order, partPrefix) is Vector2[] original)
				expanded[(int)Godot.Mesh.ArrayType.TexUV] = original;
			built.AddSurfaceFromArrays(prim, expanded);
			built.SurfaceSetMaterial(s, src.SurfaceGetMaterial(s));
		}

		built.SetMeta("gsb_cloth_done_" + partPrefix, true);
		src.SetMeta(metaKey, built);
		return built;
	}

	// The panel of one triangle: the dominant axis of its normal, the same rule the old
	// shader used per fragment.
	private static string PanelDir(Vector3 normal)
	{
		Vector3 an = normal.Abs();
		bool useZ = an.Z >= an.X && an.Z >= an.Y;
		bool useX = !useZ && an.X >= an.Y;
		return useZ ? (normal.Z > 0f ? "Front" : "Back")
			: useX ? (normal.X > 0f ? "Right" : "Left")
			: (normal.Y > 0f ? "Top" : "Bottom");
	}

	// One panel UV for one rest-pose vertex of a triangle that uses `dir`.
	private static Vector2 ClothPanelUv(string part, Vector3 pos, string dir, Vector3 min, Vector3 max)
	{
		string key = part + "." + dir;
		if (!_shirtPanels.TryGetValue(key, out Rect2I panel)) panel = _pantsPanels[key];

		Vector3 span = new(
			Mathf.Max(max.X - min.X, 0.0001f),
			Mathf.Max(max.Y - min.Y, 0.0001f),
			Mathf.Max(max.Z - min.Z, 0.0001f));
		Vector3 t = new(
			Mathf.Clamp((pos.X - min.X) / span.X, 0f, 1f),
			Mathf.Clamp((pos.Y - min.Y) / span.Y, 0f, 1f),
			Mathf.Clamp((pos.Z - min.Z) / span.Z, 0f, 1f));

		Vector2 face;
		switch (dir)
		{
			case "Back": face = new(1f - t.X, 1f - t.Y); break;
			case "Right": face = new(1f - t.Z, 1f - t.Y); break;
			case "Left": face = new(t.Z, 1f - t.Y); break;
			case "Top": face = new(t.X, t.Z); break;
			case "Bottom": face = new(t.X, 1f - t.Z); break;
			default: face = new(t.X, 1f - t.Y); break;
		}

		var origin = PanelOrigin(key);
		float pw = panel.Size.X * ClothingScale, ph = panel.Size.Y * ClothingScale;
		return new((origin.X + Math.Clamp(face.X * pw, 0.5f, pw - 0.5f)) / AtlasWidth,
			(origin.Y + Math.Clamp(face.Y * ph, 0.5f, ph - 0.5f)) / AtlasHeight);
	}

	// Copies every vertex attribute into one copy per triangle corner, in `order`.
	private static Godot.Collections.Array SplitPerTriangle(Godot.Collections.Array arrays, int[] order, int vertexCount)
	{
		Godot.Collections.Array result = new();
		result.Resize(arrays.Count);
		for (int t = 0; t < arrays.Count; t++)
		{
			Godot.Variant v = arrays[t];
			switch (v.VariantType)
			{
				case Godot.Variant.Type.PackedVector3Array:
				{
					Vector3[] src = v.AsVector3Array();
					Vector3[] dst = new Vector3[order.Length];
					for (int i = 0; i < order.Length; i++) dst[i] = src[order[i]];
					result[t] = dst;
					break;
				}
				case Godot.Variant.Type.PackedVector2Array:
				{
					Vector2[] src = v.AsVector2Array();
					Vector2[] dst = new Vector2[order.Length];
					for (int i = 0; i < order.Length; i++) dst[i] = src[order[i]];
					result[t] = dst;
					break;
				}
				case Godot.Variant.Type.PackedColorArray:
				{
					Color[] src = v.AsColorArray();
					Color[] dst = new Color[order.Length];
					for (int i = 0; i < order.Length; i++) dst[i] = src[order[i]];
					result[t] = dst;
					break;
				}
				case Godot.Variant.Type.PackedFloat32Array:
				{
					float[] src = v.AsFloat32Array();
					int stride = vertexCount > 0 ? src.Length / vertexCount : 0;
					float[] dst = new float[order.Length * stride];
					for (int i = 0; i < order.Length; i++)
						for (int c = 0; c < stride; c++)
							dst[i * stride + c] = src[order[i] * stride + c];
					result[t] = dst;
					break;
				}
				case Godot.Variant.Type.PackedInt32Array:
				{
					int[] src = v.AsInt32Array();
					int stride = vertexCount > 0 ? src.Length / vertexCount : 0;
					int[] dst = new int[order.Length * stride];
					for (int i = 0; i < order.Length; i++)
						for (int c = 0; c < stride; c++)
							dst[i * stride + c] = src[order[i] * stride + c];
					result[t] = dst;
					break;
				}
				default:
					result[t] = v;
					break;
			}
		}

		// The split mesh is one vertex per triangle corner. It still needs an index
		// buffer: Godot rejects skinning (bones + weights) on a mesh without indices
		// with the error "index_array_len==NO_INDEX_ARRAY". The index list is just
		// 0..n-1, so it adds no shared vertices.
		if (result.Count <= (int)Godot.Mesh.ArrayType.Index)
			result.Resize((int)Godot.Mesh.ArrayType.Index + 1);
		int[] triangles = new int[order.Length];
		for (int i = 0; i < triangles.Length; i++) triangles[i] = i;
		result[(int)Godot.Mesh.ArrayType.Index] = triangles;
		return result;
	}

	private void RemapClothingUVs()
	{
		// Bind the baked-UV2 meshes. The clothing UV no longer depends on the pose, so
		// it cannot move while the avatar runs, jumps or dies.
		if (TorsoMeshInstance != null) TorsoMeshInstance.Mesh = ClothPanelMesh(TorsoMeshInstance.Mesh, "Torso");
		if (LeftArmMeshInstance != null) LeftArmMeshInstance.Mesh = ClothPanelMesh(LeftArmMeshInstance.Mesh, "LeftArm");
		if (RightArmMeshInstance != null) RightArmMeshInstance.Mesh = ClothPanelMesh(RightArmMeshInstance.Mesh, "RightArm");
		if (LeftLegMeshInstance != null) LeftLegMeshInstance.Mesh = ClothPanelMesh(LeftLegMeshInstance.Mesh, "LeftLeg");
		if (RightLegMeshInstance != null) RightLegMeshInstance.Mesh = ClothPanelMesh(RightLegMeshInstance.Mesh, "RightLeg");
		// The head bounds are only known after the GLB surfaces are bound.
		ApplyFaceDecal();
	}

	// Sets ExtraCullMargin on all avatar limb/head meshes so skinned/animated surfaces don't
	// get culled (and disappear) when the camera is at certain angles. Called after GLB mesh
	// binding and after any runtime mesh creation (head/neck/claw fallback meshes).
	private void HardenedAvatarMeshes()
	{
		float margin = 1.0f;
		void SetMargin(MeshInstance3D? mi)
		{
			if (mi != null && mi.Mesh != null)
				mi.ExtraCullMargin = margin;
		}
		SetMargin(HeadMeshInstance);
		SetMargin(TorsoMeshInstance);
		SetMargin(LeftArmMeshInstance);
		SetMargin(RightArmMeshInstance);
		SetMargin(LeftLegMeshInstance);
		SetMargin(RightLegMeshInstance);
		if (AvatarGLB != null)
		{
			foreach (MeshInstance3D mi in AvatarGLB.FindChildren("*", "MeshInstance3D", true, false))
				SetMargin(mi);
		}
	}

	// Applies warm skin material to all claw surfaces (Surface_6, Surface_7, Surface_9, Surface_10)
	// across every MeshInstance3D inside AvatarGLB, so Pants/Shirt never touch them.
	// Called at end of Init(), UpdateClothMaterials(), ApplyBodyPart(), and ClearAppearance().
	private void ApplyClawSkinMaterials()
	{
		if (AvatarGLB == null) return;
		foreach (MeshInstance3D mi in AvatarGLB.FindChildren("*", "MeshInstance3D", true, false))
		{
			string name = mi.Name;
			if (name is "Surface_6" or "Surface_7" or "Surface_9" or "Surface_10")
			{
				var skin = name is "Surface_9" or "Surface_10" ? _clawSkinMat : _rightClawSkinMat;
				mi.MaterialOverride = skin;
				for (int s = 0; s < mi.GetSurfaceOverrideMaterialCount(); s++)
					mi.SetSurfaceOverrideMaterial(s, skin);
			}
		}
		if (LeftHandClawThumb != null) LeftHandClawThumb.MaterialOverride = _clawSkinMat;
		if (LeftHandClawGripper != null) LeftHandClawGripper.MaterialOverride = _clawSkinMat;
		if (RightHandClawThumb != null) RightHandClawThumb.MaterialOverride = _rightClawSkinMat;
		if (RightHandClawGripper != null) RightHandClawGripper.MaterialOverride = _rightClawSkinMat;
	}

	private static void BindLimbMaterial(MeshInstance3D? mi, ShaderMaterial mat)
	{
		if (mi == null || mi.Mesh == null) return;
		mi.MaterialOverride = mat;
		for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
			mi.SetSurfaceOverrideMaterial(i, mat);
	}

	private void UpdateClothMaterials()
	{
		// currently the head gets a unique material since its face isn't baked into the texture

		// Separate Shirt and Pants clothing items
		Clothing[] clothings = GetChildrenOfClass<Clothing>();
		List<Clothing> shirtClothings = [];
		List<Clothing> pantsClothings = [];
		foreach (Clothing clothing in clothings)
		{
			if (clothing.Type == Clothing.ClothingType.Pants)
				pantsClothings.Add(clothing);
			else
				shirtClothings.Add(clothing);
		}

		// Build Shirt composite (Torso + Arms)
		ImageTexture? shirtComposite = BuildClothingComposite(shirtClothings, pants: false);
		// Build Pants composite (Legs)
		ImageTexture? pantsComposite = BuildClothingComposite(pantsClothings, pants: true);
		bool legacyShirt = shirtComposite?.GetWidth() == 1024;
		bool legacyPants = pantsComposite?.GetWidth() == 1024;
		_torsoMat.SetShaderParameter(_useUVClothingParam, legacyShirt);
		_leftArmMat.SetShaderParameter(_useUVClothingParam, legacyShirt);
		_rightArmMat.SetShaderParameter(_useUVClothingParam, legacyShirt);
		_leftLegMat.SetShaderParameter(_useUVClothingParam, legacyPants);
		_rightLegMat.SetShaderParameter(_useUVClothingParam, legacyPants);

		// Apply Shirt composite to torso and arm materials
		if (shirtComposite != null)
		{
			_torsoMat.SetShaderParameter(_albedoTexParam, shirtComposite);
			_leftArmMat.SetShaderParameter(_albedoTexParam, shirtComposite);
			_rightArmMat.SetShaderParameter(_albedoTexParam, shirtComposite);
		}
		else
		{
			_torsoMat.SetShaderParameter(_albedoTexParam, default);
			_leftArmMat.SetShaderParameter(_albedoTexParam, default);
			_rightArmMat.SetShaderParameter(_albedoTexParam, default);
		}

		// Apply Pants composite to leg materials
		if (pantsComposite != null)
		{
			_leftLegMat.SetShaderParameter(_albedoTexParam, pantsComposite);
			_rightLegMat.SetShaderParameter(_albedoTexParam, pantsComposite);
		}
		else
		{
			_leftLegMat.SetShaderParameter(_albedoTexParam, default);
			_rightLegMat.SetShaderParameter(_albedoTexParam, default);
		}

		// Refresh the panel rects and part bounds now that the meshes are bound.
		RemapClothingUVs();

		// Each GLB body part is a single-surface MeshInstance3D, so bind the limb material to
		// surface 0 and the whole-instance override. (The old code only bound extra surfaces when
		// GetSurfaceCount() > N, which is never true for this model.)
		BindLimbMaterial(TorsoMeshInstance, _torsoMat);
		BindLimbMaterial(LeftArmMeshInstance, _leftArmMat);
		BindLimbMaterial(RightArmMeshInstance, _rightArmMat);
		BindLimbMaterial(LeftLegMeshInstance, _leftLegMat);
		BindLimbMaterial(RightLegMeshInstance, _rightLegMat);

		// Re-harden culling in case materials were rebound above.
		HardenedAvatarMeshes();

		// Final safety: claw surfaces never receive arm/torso/clothing textures
		ApplyClawSkinMaterials();
	}

	// The foremost loaded layer selects the layout. Never resize the old islands into panels.
	private static ImageTexture? BuildClothingComposite(List<Clothing> clothings, bool pants)
	{
		if (clothings.Count == 0) return null;

		List<Image> images = [];
		foreach (Clothing clothing in clothings)
		{
			Texture2D? texture = clothing.ClothTexture;
			if (texture == null) continue; // Skip unloaded ones
			images.Add(texture.GetImage());
		}
		if (images.Count == 0)
		{
			string slot = clothings[0].Type == Clothing.ClothingType.Pants ? "pants" : "shirt";
			images.Add(GD.Load<Texture2D>($"res://assets/textures/client/character/default_{slot}.png").GetImage());
		}

		static bool IsAtlas(Image image) => image.GetWidth() == 1024 && image.GetHeight() == 1024;
		bool legacy = IsAtlas(images[0]);
		int width = legacy ? 1024 : ClothingSheetWidth, height = legacy ? 1024 : ClothingSheetHeight;
		Image result = Image.CreateEmpty(width, height, false, ClothingFormat);
		Rect2I rect = new(0, 0, width, height);
		// the loop draws from back to front, like a painter
		// clothing is ordered from front to back
		for (int i = images.Count - 1; i >= 0; i--)
		{
			Image image = images[i];
			if (IsAtlas(image) != legacy) continue;
			// Godot skips these if the format or size already match
			image.Convert(ClothingFormat);
			if (image.GetWidth() != width || image.GetHeight() != height)
				image.Resize(width, height, Image.Interpolation.Lanczos);
			result.BlendRect(image, rect, Vector2I.Zero);
		}
		if (!legacy)
		{
			using var sheet = result;
			byte[] pixels = ClothingAtlas.Pack(sheet.GetData(), pants ? _pantsPanels : _shirtPanels);
			result = Image.CreateFromData(AtlasWidth, AtlasHeight, false, ClothingFormat, pixels);
			result.FixAlphaEdges();
		}
		result.GenerateMipmaps();
		return ImageTexture.CreateFromImage(result);
	}

	private void OnFaceLoaded(Resource tex)
	{
		if (tex is not Texture2D face || _faceImage?.Resource != tex) return;
		_headMat.SetShaderParameter(_albedoTexParam, face);
		if (!_faceLoaded)
		{
			_faceLoaded = true;
			AssetLoadCheckout();
		}
	}

	private void AddLoadCount()
	{
		IsAvatarLoaded = false;
		_toBeLoadedCount++;
	}

	private void AssetLoadCheckout()
	{
		_toBeLoadedCount--;
		if (_toBeLoadedCount < 0)
		{
			_toBeLoadedCount = 0;
		}
		if (!IsAvatarLoaded && _toBeLoadedCount == 0)
		{
			IsAvatarLoaded = true;
			AvatarLoaded?.Invoke();
		}
	}

	private void OnBodyLoaded(Resource? resource)
	{
		if (resource is PackedScene scene)
		{
			if (_bodyPkScene == scene) return;
			_bodyPkScene = scene;

			Node n = scene.Instantiate();

			ApplyBodyPart(n, HeadMeshInstance, "Head");
			ApplyBodyPart(n, LeftArmMeshInstance, "LeftArm");
			ApplyBodyPart(n, RightArmMeshInstance, "RightArm");
			ApplyBodyPart(n, LeftLegMeshInstance, "LeftLeg");
			ApplyBodyPart(n, RightLegMeshInstance, "RightLeg");
			ApplyBodyPart(n, TorsoMeshInstance, "Torso");

			// Re-apply claw skin materials after body mesh replacement
			ApplyClawSkinMaterials();

			n.QueueFree();
		}
		else if (resource == null)
		{
			_bodyPkScene = null;
			ApplyDefaultBodyPart(HeadMeshInstance, "Head");
			ApplyDefaultBodyPart(LeftArmMeshInstance, "LeftArm");
			ApplyDefaultBodyPart(RightArmMeshInstance, "RightArm");
			ApplyDefaultBodyPart(LeftLegMeshInstance, "LeftLeg");
			ApplyDefaultBodyPart(RightLegMeshInstance, "RightLeg");
			ApplyDefaultBodyPart(TorsoMeshInstance, "Torso");
		}
	}

	private static void ApplyDefaultBodyPart(MeshInstance3D m3d, string k)
	{
		m3d.Mesh = GD.Load<Godot.Mesh>($"res://assets/goscriptbuild/avatar/{k}.tres");
	}

	private static void ApplyBodyPart(Node source, MeshInstance3D target, string sourceName)
	{
		MeshInstance3D? m3d = null;

		// Try new path (mesh nested under BoneAttachment3D, e.g. Poly/Skeleton3D/O_Head/Head)
		var boneAttachMap = new Dictionary<string, string>
		{
			{"Head", "O_Head"},
			{"Torso", "O_UpperTorso"},
			{"LeftArm", "O_UpperArm_L"},
			{"RightArm", "O_UpperArm_R"},
			{"LeftLeg", "O_UpperLeg_L"},
			{"RightLeg", "O_UpperLeg_R"}
		};

		if (boneAttachMap.TryGetValue(sourceName, out var boneAttachName))
		{
			m3d = source.GetNodeOrNull<MeshInstance3D>($"Poly/Skeleton3D/{boneAttachName}/{sourceName}");
		}

		// Fallback to old path (direct child of Skeleton3D)
		m3d ??= source.GetNodeOrNull<MeshInstance3D>($"Poly/Skeleton3D/{sourceName}");

		if (m3d != null)
		{
			target.Mesh = m3d.Mesh;
		}
		else
		{
			throw new Exception("Invalid Body Mesh");
		}
	}

	/// <summary>
	/// Plays the death clip one time and holds its last frame until the respawn clears it.
	/// The clip never loops, and the body never goes back to idle while it is still dead
	/// (that made the player stand up before the respawn).
	/// </summary>
	[ScriptMethod]
	public void PlayDeathAnimation()
	{
		if (_glbAnimPlayer == null || string.IsNullOrEmpty(_glbDeathClip))
		{
			ReturnToIdlePose();
			return;
		}
		_deathPlaying = true;
		_glbAnimPlayer.SpeedScale = 1f;
		Animation? death = _glbAnimPlayer.GetAnimation(_glbDeathClip);
		if (death != null) death.LoopMode = Animation.LoopModeEnum.None;
		_glbAnimPlayer.Play(_glbDeathClip, 0.1);
		_glbCurrentClip = _glbDeathClip;
	}

	private void ReturnToIdlePose()
	{
		if (_glbAnimPlayer == null || string.IsNullOrEmpty(_glbIdleClip)) return;
		if (!_glbAnimPlayer.HasAnimation(_glbIdleClip)) return;
		Animation? idle = _glbAnimPlayer.GetAnimation(_glbIdleClip);
		if (idle != null) idle.LoopMode = Animation.LoopModeEnum.Linear;
		_glbAnimPlayer.Play(_glbIdleClip, 0.15);
		_glbCurrentClip = _glbIdleClip;
	}

	/// <summary>Leaves the death pose at respawn and returns to the idle loop.</summary>
	public void StopDeathAnimation()
	{
		_deathPlaying = false;
		ReturnToIdlePose();
	}

	public void StartRagdoll(Vector3? force = null)
	{
		force ??= Vector3.Zero;
		Rpc(nameof(NetStartRagdoll), force.Value);
	}

	[ScriptMethod]
	public void StopRagdoll()
	{
		Rpc(nameof(NetStopRagdoll));
	}

	[NetRpc(AuthorityMode.Authority, CallLocal = true, TransferMode = TransferMode.Reliable)]
	private async void NetStartRagdoll(Vector3 force)
	{
		if (_lastPhysicalBoneSim != null) return;
		// A model without the optional ragdoll rig must not throw when a player dies or falls.
		if (_ragdollBoneSim == null) return;

		// need duplicates cuz godot won't adapt dynamically to bones
		PhysicalBoneSimulator3D s = (PhysicalBoneSimulator3D)_ragdollBoneSim.Duplicate();

		VelocityPhysicalBone = s.GetNode<PhysicalBone3D>("Physical Bone UpperTorso");

		Skeleton.AddChild(s);

		s.Active = true;
		s.PhysicalBonesStartSimulation();

		_lastPhysicalBoneSim = s;

		VelocityPhysicalBone.LinearVelocity = force / VelocityPhysicalBone.GravityScale;
		Ragdolling = true;
		RagdollStarted.Invoke();
	}

	[NetRpc(AuthorityMode.Authority, CallLocal = true, TransferMode = TransferMode.Reliable)]
	private void NetStopRagdoll()
	{
		if (_lastPhysicalBoneSim == null) return;

		_lastPhysicalBoneSim.PhysicalBonesStopSimulation();
		_lastPhysicalBoneSim.Active = false;
		_lastPhysicalBoneSim.QueueFree();
		_lastPhysicalBoneSim = null;
		VelocityPhysicalBone = null;

		Ragdolling = false;
		RagdollStopped.Invoke();
	}

	[ScriptMethod]
	public override Dynamic GetAttachment(CharacterAttachmentEnum attachmentEnum)
	{
		if (!_attachmentEnumToDyn.TryGetValue(attachmentEnum, out Dynamic? dyn) || dyn.IsDeleted || !Node.IsInstanceValid(dyn.GDNode))
		{
			Node3D a = GetNode3DAttachment(attachmentEnum);
			dyn = New<Dynamic>();
			dyn.OverrideGDNode(a);
			_attachmentEnumToDyn[attachmentEnum] = dyn;
		}

		return dyn;
	}

	public Node3D GetNode3DAttachment(CharacterAttachmentEnum attachmentEnum)
	{
		// Hats attach directly to headSurface (rigidly on mixamorigSpine2) so they sit squarely on the cylinder head.
		if (attachmentEnum == CharacterAttachmentEnum.Head && HeadMeshInstance != null)
		{
			string hatAttachName = "Attach_HeadSurface";
			var hatAttach = HeadMeshInstance.GetNodeOrNull<Node3D>(hatAttachName);
			if (hatAttach == null)
			{
				hatAttach = new Node3D { Name = hatAttachName };
				// Position hat attachment at crown (top-center) of head AABB
				var headAabb = HeadMeshInstance.GetAabb();
				hatAttach.Position = new Vector3(headAabb.GetCenter().X, headAabb.End.Y, headAabb.GetCenter().Z);
				hatAttach.Rotation = Vector3.Zero;
				// Hat meshes are authored in the same model units as the head (the crown is
				// 0.63 wide, the head 0.52). The old 1/7 scale made every hat tiny.
				hatAttach.Scale = Vector3.One;
				HeadMeshInstance.AddChild(hatAttach);
			}
			return hatAttach;
		}

		string boneName = attachmentEnum switch
		{
			CharacterAttachmentEnum.Head => "mixamorigHead",
			CharacterAttachmentEnum.UpperTorso => "mixamorigSpine2",
			CharacterAttachmentEnum.LowerTorso => "mixamorigHips",
			CharacterAttachmentEnum.ShoulderLeft => "mixamorigLeftShoulder",
			CharacterAttachmentEnum.ShoulderRight => "mixamorigRightShoulder",
			CharacterAttachmentEnum.ElbowLeft => "mixamorigLeftForeArm",
			CharacterAttachmentEnum.ElbowRight => "mixamorigRightForeArm",
			CharacterAttachmentEnum.HandLeft => "mixamorigLeftHand",
			CharacterAttachmentEnum.HandRight => "mixamorigRightHand",
			CharacterAttachmentEnum.LegLeft => "mixamorigLeftUpLeg",
			CharacterAttachmentEnum.LegRight => "mixamorigRightUpLeg",
			CharacterAttachmentEnum.KneeLeft => "mixamorigLeftLeg",
			CharacterAttachmentEnum.KneeRight => "mixamorigRightLeg",
			_ => throw new NotImplementedException(),
		};

		int boneIdx = Skeleton.FindBone(boneName);
		if (boneIdx < 0)
		{
			GSB.PrintErr($"[GoScriptBuildModel] Bone not found: {boneName}");
			return Skeleton;
		}

		string attachName = $"Attach_{boneName}";
		var attach = Skeleton.GetNodeOrNull<BoneAttachment3D>(attachName);
		if (attach == null)
		{
			attach = new BoneAttachment3D { Name = attachName, BoneName = boneName };
			Skeleton.AddChild(attach);
		}

		var existing = attach.GetChildCount() > 0 ? attach.GetChild<Node3D>(0) : null;
		if (existing != null) return existing;

		var node = new Node3D { Name = $"{boneName}Attachment" };
		attach.AddChild(node);
		return node;
	}

	public override void RecvBlendValue(CharacterModelBlendEnum blendName, float blendValue)
	{
		if (!float.IsFinite(blendValue)) return;

		string propName = "";
		switch (blendName)
		{
			case CharacterModelBlendEnum.Sitting:
				propName = "parameters/Sit/blend_amount";
				_isSitting = blendValue > 0.5f;
				break;
			case CharacterModelBlendEnum.ToolHoldLeft:
				propName = "parameters/GearHold_L/blend_amount";
				break;
			case CharacterModelBlendEnum.ToolHoldRight:
				propName = "parameters/GearHold_R/blend_amount";
				break;
			case CharacterModelBlendEnum.LookX:
				propName = "parameters/LookXAdd/add_amount";
				break;
			case CharacterModelBlendEnum.LookY:
				propName = "parameters/LookYAdd/add_amount";
				break;
		}

		if (propName != "")
		{
			_blendTargets[propName] = blendValue;
		}
	}

	public override void RecvSpeedValue(float speedValue)
	{
		if (!float.IsFinite(speedValue)) return;

		if (AnimTree == null) return;
		_timeScaleParamName ??= "parameters/TimeScale/scale";
		AnimTree.Set(_timeScaleParamName, speedValue);
	}

	public override void ApplyCameraModifier(Camera camera)
	{
		Camera3D cam3D = camera.Camera3D;
		Transform3D camTransform = cam3D.GlobalTransform;
		Transform3D charTransform = GetGlobalTransform();

		Vector3 camForward = -camTransform.Basis.Z.Normalized();

		Vector3 localForward = charTransform.Basis.Inverse() * camForward;
		localForward = localForward.Normalized();

		float lookY = Mathf.Clamp(localForward.Y, -1f, 1f);
		float lookX = -localForward.X;

		NetRecvLookBlend(lookY, lookX);

		double now = Time.GetTicksMsec() / 1000.0;
		bool changed = !Mathf.IsEqualApprox(lookX, _lastLookBlendX, 0.005f) || !Mathf.IsEqualApprox(lookY, _lastLookBlendY, 0.005f);

		if ((changed && now >= _lastNetUpdateTime + NetLookBlendUpdateInterval) || now >= _lastNetUpdateTime + 1)
		{
			_lastNetUpdateTime = now;
			_lastLookBlendX = lookX;
			_lastLookBlendY = lookY;
			Rpc(nameof(NetRecvLookBlend), lookY, lookX);
		}
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.UnreliableOrdered)]
	private void NetRecvLookBlend(float lookYBlend, float lookXBlend)
	{
		RecvBlendValue(CharacterModelBlendEnum.LookX, lookXBlend);
		RecvBlendValue(CharacterModelBlendEnum.LookY, lookYBlend);
	}

	[ScriptMethod]
	public void LoadAppearance(int userID, bool loadTool = true)
	{
		ClearAppearance();
		_ = InternalLoadAppearance(userID, loadTool);
	}

	[ScriptMethod]
	public void LoadGuestAppearance()
	{
		ClearAppearance();
		AddDefaultClothing();
	}

	[ScriptMethod]
	public void ClearAppearance()
	{
		_loadAppearanceCount++;
		HeadColor = _warmSkinTone;
		TorsoColor = _cobaltBlue;
		LeftArmColor = _warmSkinTone;
		RightArmColor = _warmSkinTone;
		LeftLegColor = _charcoalGray;
		RightLegColor = _charcoalGray;
		FaceImage = null;
		_faceOverrided = false;
		_bodyOverrided = false;

		foreach (Instance item in GetChildren())
		{
			if (item is Accessory or Clothing)
			{
				item.Delete();
			}
		}

		ApplyClawSkinMaterials();
	}

	private static void MatSetAlbedo(ShaderMaterial mat, Color albedo)
	{
		// Always use _limbShader (which supports alpha via ALPHA = albedo.a).
		// Never swap to _transparentLimbShader: that would discard the baked clothing UV.
		mat.SetShaderParameter(_albedoParam, albedo);
	}

	// The guest look: built-in shirt, pants and face, with no website call. Guests and
	// the local play test use it, so the play test player always has clothing to test.
	private void AddDefaultClothing()
	{
		GSBImageAsset defaultShirt = New<GSBImageAsset>();
		defaultShirt.LocalFilePath = "res://assets/textures/client/character/default_shirt.png";
		Clothing shirt = New<Clothing>();
		shirt.Name = "Default Shirt";
		shirt.Image = defaultShirt;
		shirt.Type = Clothing.ClothingType.Shirt;
		shirt.Parent = this;

		GSBImageAsset defaultPants = New<GSBImageAsset>();
		defaultPants.LocalFilePath = "res://assets/textures/client/character/default_pants.png";
		Clothing pants = New<Clothing>();
		pants.Name = "Default Pants";
		pants.Image = defaultPants;
		pants.Type = Clothing.ClothingType.Pants;
		pants.Parent = this;
	}

	private static Color MatGetAlbedo(ShaderMaterial mat) => (Color)mat.GetShaderParameter(_albedoParam);

	private static ShaderMaterial CreateHeadMaterial()
	{
		ShaderMaterial mat = new() { Shader = _limbShader };
		// The website samples the face with the GLB's own UVs, not clothing panels.
		mat.SetShaderParameter(_useUVClothingParam, true);
		if (_defaultFace != null)
		{
			mat.SetShaderParameter(_albedoTexParam, _defaultFace);
		}
		return mat;
	}

	internal async Task<AvatarLoadResponse> InternalLoadAppearance(int userID, bool loadTool = false, bool loadToolNpc = false)
	{
		_loadAppearanceCount++;

		// Prevent reloading
		int myCount = _loadAppearanceCount;

		APIAvatarResponse? avatarData = null;

		// LAN guests (1_000_000_000 + peer), offline play and the local play test have no
		// website avatar. Asking the site for them returned an HTML page and wasted a round
		// trip, so they get the built-in guest shirt, pants and face straight away.
		bool localDefaultsOnly = userID <= 0 || userID >= 1_000_000_000 || OS.HasFeature("offline");

		if (!localDefaultsOnly)
		{
			try
			{
				avatarData = await GoScriptBuildAPI.GetUserAvatarFromID(userID);
			}
			catch (Exception ex)
			{
				GSB.PrintErr($"[GoScriptBuildModel] Avatar API fetch failed for user {userID}, using local GSB defaults: {ex.Message}");
			}
		}

		if (myCount != _loadAppearanceCount) throw new OperationCanceledException("The avatar is cancelled");

		if (IsDeleted)
		{
			throw new OperationCanceledException("The avatar is deleted");
		}

		// Apply body color — GSB default palette when API unavailable
		APIAvatarResponse data = avatarData ?? new APIAvatarResponse();
		GSB.Print($"[GSB Avatar] {(avatarData.HasValue ? "Website" : "Guest")} appearance: {data.Assets?.Length ?? 0} equipped assets");
		HeadColor = Color.FromString(data.Colors.Head, _warmSkinTone);
		TorsoColor = Color.FromString(data.Colors.Torso, _cobaltBlue);
		LeftArmColor = Color.FromString(data.Colors.LeftArm, _warmSkinTone);
		RightArmColor = Color.FromString(data.Colors.RightArm, _warmSkinTone);
		LeftLegColor = Color.FromString(data.Colors.LeftLeg, _charcoalGray);
		RightLegColor = Color.FromString(data.Colors.RightLeg, _charcoalGray);

		bool hasTool = false;

		// A failed site call leaves Assets null. Without this guard the loop threw.
		foreach (APIAvatarAsset asset in data.Assets ?? [])
		{
			if (asset.Type == "clothing")
			{
				GSBImageAsset txt = New<GSBImageAsset>();
				txt.ImageID = (uint)asset.ID;
				Clothing c = New<Clothing>();
				c.Name = asset.Name;
				c.Image = txt;
				// Prefer the saved slot; legacy API responses only carried a name hint.
				string lowerName = asset.Name.ToLowerInvariant();
				if (asset.AccessoryType == "pants" || (asset.AccessoryType != "shirt" && lowerName.Contains("pants")))
				{
					c.Type = Clothing.ClothingType.Pants;
				}
				else
				{
					c.Type = Clothing.ClothingType.Shirt; // Default to Shirt for unknown clothing types
				}
				c.Parent = this;
			}
			else if (asset.Type == "face")
			{
				if (_faceOverrided) continue;
				GSBImageAsset face = New<GSBImageAsset>();
				face.ImageID = (uint)asset.ID;
				FaceImage = face;
			}
			else if (asset.Type == "body")
			{
				if (_bodyOverrided) continue;
				var body = New<GSBMeshAsset>();
				body.AssetID = (uint)asset.ID;
				BodyMesh = body;
			}
			else if (asset.Type == "hat" || asset.Type == "tool")
			{
				try
				{
					if (asset.Type == "hat")
					{
						Root.Insert.CreateAccessory(asset.ID, asset.Name, asset.AccessoryType).Parent = this;
					}
					else if (Parent is Player plr && loadTool)
					{
						hasTool = true;
						if (plr.Inventory.FindChild(asset.Name) == null && plr.HoldingTool?.Name != asset.Name)
						{
							Root.Insert.CreateTool(asset.ID, asset.Name).Parent = plr.Inventory;
						}
					}
					else if (Parent is NPC npc && loadToolNpc)
					{
						hasTool = true;
						npc.EquipTool(Root.Insert.CreateTool(asset.ID, asset.Name));
					}
				}
				catch (Exception ex)
				{
					GSB.PrintErr(ex);
				}
			}
		}

		// Guests, offline play and the local play test have no website avatar, so they get
		// the built-in guest shirt and pants. A signed-in website account gets exactly what
		// the website shows: if the account has no shirt, the avatar has no shirt.
		if (avatarData == null) AddDefaultClothing();

		AssetLoadCheckout();

		return new() { HasTool = hasTool };
	}

	internal async Task WaitForAppearanceLoad()
	{
		if (FaceImage != null && !FaceImage.IsResourceLoaded)
		{
			await FaceImage.ResourceLoadedInternal.Wait();
		}
		if (BodyMesh != null && !BodyMesh.IsResourceLoaded)
		{
			await BodyMesh.ResourceLoadedInternal.Wait();
		}

		Instance checkOn = this;

		// Check on NPC for loading tools
		if (Parent is NPC)
		{
			checkOn = Parent;
		}

		foreach (var item in checkOn.GetDescendants())
		{
			if (item is Mesh m)
			{
				if (m.Loading)
				{
					await m.Loaded.Wait();
				}
			}
			else if (item is Clothing c)
			{
				if (c.Image != null && !c.Image.IsResourceLoaded)
				{
					await c.Image.ResourceLoadedInternal.Wait();
				}
			}
		}
	}

	internal void QueueRenderCloth()
	{
		_updateClothDirty = true;
	}

	public void SetAnimationOverrideTo(bool to)
	{
		AnimTree.Active = !to;
	}

	/// <summary>
	/// Set claw-clamp amount for both hands (0 = open, 1 = fully clamped).
	/// </summary>
	public void SetHandClamp(float amount)
	{
		_handClampTarget = Mathf.Clamp(amount, 0f, 1f);
	}

	/// <summary>
	/// Recursively finds all nodes of type T within the given node (including itself).
	/// </summary>
	private static List<T> FindNodesOfType<T>(Node from) where T : Node
	{
		var result = new List<T>();
		if (from is T t) result.Add(t);
		foreach (Node child in from.GetChildren())
			result.AddRange(FindNodesOfType<T>(child));
		return result;
	}

	/// <summary>
	/// Strips mixamorigNeck/mixamorigHead tracks from every animation so the head never warps.
	/// match against both TrackGetPath string and GetConcatenatedSubNames() (case-insensitive).
	/// mixamorigSpine/Spine1/Spine2 tracks are kept intact so head stays rigidly attached
	/// to the upper torso and leans naturally with it.
	/// </summary>
	private void StripNeckHeadTracks(AnimationPlayer animPlayer)
	{
		foreach (var name in animPlayer.GetAnimationList())
		{
			if (!animPlayer.HasAnimation(name)) continue;
			var anim = animPlayer.GetAnimation(name);
			if (anim == null) continue;

			for (int i = anim.GetTrackCount() - 1; i >= 0; i--)
			{
				var path = anim.TrackGetPath(i);
				var pathStr = path.ToString();
				var subNames = path.GetConcatenatedSubNames().ToString();
				if (pathStr.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0 ||
					pathStr.IndexOf("neck", StringComparison.OrdinalIgnoreCase) >= 0 ||
					subNames.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0 ||
					subNames.IndexOf("neck", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					anim.RemoveTrack(i);
				}
			}
		}
	}

	/// <summary>
	/// Caches right-arm hold rotations from Fish Overhand Idle at time 0.0
	/// so the right arm stays raised holding the tool during Walk/Sprint/Jump.
	/// </summary>
	private void CacheRightArmIdleRotations()
	{
		_rightArmIdleRotations.Clear();
		if (string.IsNullOrEmpty(_glbToolIdleClip) || _glbAnimPlayer == null ||
			!_glbAnimPlayer.HasAnimation(_glbToolIdleClip) || Skeleton == null) return;

		// Remember current playback state
		string prevClip = _glbAnimPlayer.CurrentAnimation;
		bool wasPlaying = _glbAnimPlayer.IsPlaying();
		double prevSeek = string.IsNullOrEmpty(prevClip) ? 0 : _glbAnimPlayer.GetCurrentAnimationPosition();

		// Seek to tool idle at time 0 to sample the right-arm hold pose
		_glbAnimPlayer.Play(_glbToolIdleClip);
		_glbAnimPlayer.Seek(0.0, true);

		string[] rightArmBones = { "mixamorigRightShoulder", "mixamorigRightArm",
			"mixamorigRightForeArm", "mixamorigRightHand" };

		foreach (var bone in rightArmBones)
		{
			int boneIdx = Skeleton.FindBone(bone);
			if (boneIdx >= 0)
				_rightArmIdleRotations[bone] = Skeleton.GetBonePoseRotation(boneIdx);
		}

		// Restore previous playback state
		if (!string.IsNullOrEmpty(prevClip))
		{
			_glbAnimPlayer.Play(prevClip);
			_glbAnimPlayer.Seek(prevSeek, true);
		}
		if (!wasPlaying)
			_glbAnimPlayer.Stop();

		if (_rightArmIdleRotations.Count > 0)
		{
			GD.Print($"[GSB Anim] Cached right-arm tool-hold rotations for bones: " +
				string.Join(", ", _rightArmIdleRotations.Keys));
		}
	}

	internal struct AvatarLoadResponse()
	{
		public bool HasTool = false;
	}
}
