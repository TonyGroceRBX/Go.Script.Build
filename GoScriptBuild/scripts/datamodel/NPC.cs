// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Godot.Collections;
using GoScriptBuild.Attributes;
using GoScriptBuild.Client;
using GoScriptBuild.Networking;
using GoScriptBuild.Scripting;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using GoScriptBuild.Providers.PlayerMovement;
using System;

namespace GoScriptBuild.Datamodel;

[Instantiable]
public partial class NPC : Physical
{
	private const float CoyoteTime = 0.15f;
	private const float NavigationDistance = 2.25f;
	public const float BodyRotateLerp = 10f;
	private const float StepHeight = 1.5f;
	private Tool? _holdingTool;
	private Seat? _sittingIn;
	private CharacterModel? _sitPoseModel;
	private Node? _seatCollisionNode;
	private CharacterModel? _character;
	private Dynamic? _moveTarget;

	public CharacterBody3D CharBody3D = null!;
	public const float ForwardRaycastRange = 1;
	public const float StairForwardRaycastRange = 4;
	public const float NameTagHeightMinus = 3f;
	private Vector3 _vertical = Vector3.Up;
	private Vector3 _seatOffset = new(0, 1.7f, 0);
	private float _health = 100;
	private RemoteTransform3D? _toolRemoteTransform;
	internal RemoteTransform3D? ToolMount => _toolRemoteTransform; // GSB: for HeldPose
	private float _maxHealth = 100;
	private float _jumpPower = 36;
	private float _walkSpeed = 16;
	private PlayerMovementModeEnum _movementMode = PlayerMovementModeEnum.Default;
	private string _displayName = "";
	protected RayCast3D FootFwdRaycast = null!;
	private Sound? _jumpSound;
	private bool _lastOnFloorState = false;
	private float _timeSinceGrounded = 0f;
	private bool _coyoteUsed = false;
	private Node3D? _navAgentContainer;
	private NavigationAgent3D? _navAgent;

	private Vector3 _nametagOffset = Vector3.Zero;
	private Vector3 _fixedNametagOffset = new(0, 3.6f, 0);
	private float _nametagVisibleRadius = 40;
	private bool _useNametag = true;
	protected Nametag? Nametag;

	// Pending properties to apply to character
	private Color? _pendingHeadColor;
	private Color? _pendingTorsoColor;
	private Color? _pendingLeftArmColor;
	private Color? _pendingRightArmColor;
	private Color? _pendingLeftLegColor;
	private Color? _pendingRightLegColor;
	private int? _pendingFaceID;

	protected override float PositionSyncThreshold => 0.1f;
	protected override float RotationSyncThreshold => 1f;

	[Editable, ScriptProperty, SyncVar(Unreliable = true, AllowAuthorWrite = true)]
	public override Vector3 Velocity
	{
		get
		{
			return CharacterVelocity;
		}
		set
		{
			if (this is Player plr)
			{
				plr.LastVelocity = value;
				plr.ExternalVelocity = value;
			}

			CharacterVelocity = value;

			OnPropertyChanged();
		}
	}

	internal void ApplyInternalVelocity(Vector3 velocity)
	{
		UpdateVelocityInternal(velocity);
		CharacterVelocity = velocity;
		OnPropertyChanged(nameof(Velocity));
	}


	[Editable, ScriptProperty, NoSync, Attributes.Obsolete("Apply them to Character"), CloneIgnore]
	public Color HeadColor
	{
		get => (Character is GoScriptBuildModel goscriptbuildn) ? goscriptbuildn.HeadColor : _pendingHeadColor ?? new Color();
		set
		{
			if (Character is GoScriptBuildModel goscriptbuildn)
			{
				goscriptbuildn.HeadColor = value;
				_pendingHeadColor = null;
			}
			else
			{
				_pendingHeadColor = value;
			}
		}
	}

	[Editable, ScriptProperty, NoSync, Attributes.Obsolete("Apply them to Character instead"), CloneIgnore]
	public Color TorsoColor
	{
		get => (Character is GoScriptBuildModel goscriptbuildn) ? goscriptbuildn.TorsoColor : _pendingTorsoColor ?? new Color();
		set
		{
			if (Character is GoScriptBuildModel goscriptbuildn)
			{
				goscriptbuildn.TorsoColor = value;
				_pendingTorsoColor = null;
			}
			else
			{
				_pendingTorsoColor = value;
			}
		}
	}

	[Editable, ScriptProperty, NoSync, Attributes.Obsolete("Apply them to Character instead"), CloneIgnore]
	public Color LeftArmColor
	{
		get => (Character is GoScriptBuildModel goscriptbuildn) ? goscriptbuildn.LeftArmColor : _pendingLeftArmColor ?? new Color();
		set
		{
			if (Character is GoScriptBuildModel goscriptbuildn)
			{
				goscriptbuildn.LeftArmColor = value;
				_pendingLeftArmColor = null;
			}
			else
			{
				_pendingLeftArmColor = value;
			}
		}
	}

	[Editable, ScriptProperty, NoSync, Attributes.Obsolete("Apply them to Character instead"), CloneIgnore]
	public Color RightArmColor
	{
		get => (Character is GoScriptBuildModel goscriptbuildn) ? goscriptbuildn.RightArmColor : _pendingRightArmColor ?? new Color();
		set
		{
			if (Character is GoScriptBuildModel goscriptbuildn)
			{
				goscriptbuildn.RightArmColor = value;
				_pendingRightArmColor = null;
			}
			else
			{
				_pendingRightArmColor = value;
			}
		}
	}

	[Editable, ScriptProperty, NoSync, Attributes.Obsolete("Apply them to Character instead"), CloneIgnore]
	public Color LeftLegColor
	{
		get => (Character is GoScriptBuildModel goscriptbuildn) ? goscriptbuildn.LeftLegColor : _pendingLeftLegColor ?? new Color();
		set
		{
			if (Character is GoScriptBuildModel goscriptbuildn)
			{
				goscriptbuildn.LeftLegColor = value;
				_pendingLeftLegColor = null;
			}
			else
			{
				_pendingLeftLegColor = value;
			}
		}
	}

	[Editable, ScriptProperty, NoSync, Attributes.Obsolete("Apply them to Character instead"), CloneIgnore]
	public Color RightLegColor
	{
		get => (Character is GoScriptBuildModel goscriptbuildn) ? goscriptbuildn.RightLegColor : _pendingRightLegColor ?? new Color();
		set
		{
			if (Character is GoScriptBuildModel goscriptbuildn)
			{
				goscriptbuildn.RightLegColor = value;
				_pendingRightLegColor = null;
			}
			else
			{
				_pendingRightLegColor = value;
			}
		}
	}

	[Editable, ScriptProperty, NoSync, Attributes.Obsolete("Apply them to Character instead"), CloneIgnore]
	public int FaceID
	{
		get => (Character is GoScriptBuildModel goscriptbuildn) ? goscriptbuildn.FaceID : _pendingFaceID ?? 0;
		set
		{
			if (Character is GoScriptBuildModel goscriptbuildn)
			{
				goscriptbuildn.FaceID = value;
				_pendingFaceID = null;
			}
			else
			{
				_pendingFaceID = value;
			}
		}
	}

	[Editable, ScriptProperty]
	public Vector3 SeatOffset
	{
		get => _seatOffset;
		set
		{
			_seatOffset = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public float Health
	{
		get => _health;
		set
		{
			if (this is Player plr && !plr.IsReady) return;
			float oldHealth = _health;
			_health = value;
			if (_health <= 0 && !IsDead)
			{
				TriggerNPCDead();
			}
			else if (GoScriptBuild.Avatar.AvatarRagdoll.ComesBack(IsDead, _health, this is Player, Root?.Network?.IsServer ?? true))
			{
				// GSB: Respawn() runs on the server. Another screen only sees the health come back, and has to stand the body up itself.
				// Do-Not-Break: without this a respawned bot walked and shot as a limp body and could not be seen to die again.
				StandUpAgain();
			}
			Nametag?.UpdateNameTag();
			OnPropertyChanged();
			if (_health != oldHealth)
			{
				HealthChanged.Invoke(_health, oldHealth);
			}
		}
	}

	[Editable, ScriptProperty]
	public float MaxHealth
	{
		get => _maxHealth;
		set
		{
			_maxHealth = value;
			Nametag?.UpdateNameTag();
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public float JumpPower
	{
		get => _jumpPower;
		set
		{
			_jumpPower = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public float WalkSpeed
	{
		get => _walkSpeed;
		set
		{
			_walkSpeed = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public PlayerMovementModeEnum MovementMode
	{
		get => _movementMode;
		set
		{
			_movementMode = value;

			if (this is Player plr)
			{
				plr.PlayerMovement = _movementMode switch
				{
					PlayerMovementModeEnum.Default => new DefaultMovement() { Root = Root, Target = plr },
					_ => null,
				};
			}

			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public bool UseNametag
	{
		get => _useNametag;
		set
		{
			_useNametag = value;
			Nametag?.UpdateNameTag();
			OnPropertyChanged();
		}
	}


	[Editable, ScriptProperty]
	public Vector3 NametagOffset
	{
		get => _nametagOffset;
		set
		{
			_nametagOffset = value;
			RecalculateNametagOffset();
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public float NametagVisibleRadius
	{
		get => _nametagVisibleRadius;
		set
		{
			_nametagVisibleRadius = value;
			Nametag?.UpdateNameTag();
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public string DisplayName
	{
		get => _displayName;
		set
		{
			_displayName = value;
			Nametag?.UpdateNameTag();
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public Sound? JumpSound
	{
		get => _jumpSound;
		set
		{
			_jumpSound = value;
			OnPropertyChanged();
		}
	}

	[SyncVar, ScriptProperty]
	public bool IsSitting { get; internal set; } = false;

	[SyncVar, ScriptProperty]
	public bool IsDead { get; internal set; } = false;

	[SyncVar, ScriptProperty]
	public Tool? HoldingTool
	{
		get
		{
			if (_holdingTool != null && _holdingTool.IsDeleted)
			{
				_holdingTool = null;
			}
			return _holdingTool;
		}
		internal set => _holdingTool = value;
	}

	[SyncVar, ScriptProperty]
	public Seat? SittingIn
	{
		get
		{
			if (_sittingIn != null && _sittingIn.IsDeleted)
			{
				_sittingIn = null;
			}
			return _sittingIn;
		}
		internal set => _sittingIn = value;
	}

	[Editable, ScriptProperty, SyncVar]
	public CharacterModel? Character
	{
		get
		{
			if (_character != null && _character.IsDeleted)
			{
				_character = null;
			}
			return _character;
		}
		internal set => _character = value;
	}

	[ScriptMethod]
	public CharacterModel SetCharacterModel(CharacterModel template)
	{
		if (Root?.Network?.IsServer != true)
		{
			throw new InvalidOperationException("Character models can only be changed by the server.");
		}
		if (template == null || template.Root != Root)
		{
			throw new ArgumentException("The character template must belong to this world.", nameof(template));
		}

		CharacterModel replacement = (CharacterModel)template.Clone();
		CharacterModel? previous = Character;
		Character = replacement;
		replacement.Name = "Character";
		replacement.Parent = this;
		replacement.SetNetworkAuthority(NetworkAuthority, false);
		if (replacement is GoScriptBuildModel goScriptBuildModel)
		{
			goScriptBuildModel.Animator?.SetNetworkAuthority(NetworkAuthority, false);
		}
		if (previous != null && previous != replacement)
		{
			previous.Delete();
		}
		OnPropertyChanged(nameof(Character));
		return replacement;
	}

	[Editable, ScriptProperty, SyncVar]
	public Vector3 Vertical
	{
		get => _vertical;
		set
		{
			_vertical = value;
			CharBody3D.UpDirection = value;
			OnPropertyChanged();
		}
	}

	[SyncVar, ScriptProperty]
	public Dynamic? MoveTarget
	{
		get
		{
			if (_moveTarget != null && _moveTarget.IsDeleted)
			{
				_moveTarget = null;
			}
			return _moveTarget;
		}
		set => _moveTarget = value;
	}

	[ScriptProperty, ScriptLegacyProperty("Grounded")]
	public bool IsOnGround => CharBody3D.IsOnFloor();

	[ScriptProperty]
	public bool IsOnCeiling => CharBody3D.IsOnCeiling();

	[ScriptProperty] public float NavDestinationDistance => _navAgent == null ? Mathf.Inf : _navAgent.DistanceToTarget();

	[ScriptProperty]
	public bool NavDestinationReached { get; private set; } = false;

	[ScriptProperty] public bool NavDestinationValid => _navAgent != null && _navAgent.IsTargetReachable();

	public Vector3 CharacterVelocity = Vector3.Zero;

	[ScriptProperty]
	public GSBSignal Died { get; private set; } = new();

	[ScriptProperty]
	public GSBSignal<float, float> HealthChanged { get; private set; } = new();

	[ScriptProperty]
	public GSBSignal Jumped { get; private set; } = new();

	[ScriptProperty]
	public GSBSignal LeftGround { get; private set; } = new();

	[ScriptProperty]
	public GSBSignal<Seat> Seated { get; private set; } = new();

	[ScriptProperty]
	public GSBSignal<Seat> Unseated { get; private set; } = new();

	[ScriptProperty]
	public GSBSignal Landed { get; private set; } = new();

	[ScriptProperty]
	public GSBSignal NavFinished { get; private set; } = new();

	public override Node CreateGDNode()
	{
		return new CharacterBody3D() { FloorMaxAngle = Mathf.DegToRad(80f) };
	}

	public override void InitGDNode()
	{
		CharBody3D = (CharacterBody3D)GDNode;
		base.InitGDNode();
	}

	public override void Init()
	{
		base.Init();
		EnsureTouchArea();
		OverridePhysicsProcess = true;

		// Create nametag
		if (!Globals.IsHeadless)
		{
			Nametag = Globals.CreateInstanceFromScene<Nametag>("res://scenes/client/spatial/nametag.tscn");
			Nametag.Target = this;
			GDNode3D.AddChild(Nametag);
			excludedBoundNodes.Add(Nametag);
		}

		FootFwdRaycast = new();
		GDNode3D.AddChild(FootFwdRaycast, false, Node.InternalMode.Front);
		FootFwdRaycast.Position = new Vector3(0, -3, 0);
		FootFwdRaycast.TargetPosition = new Vector3(0, 0, ForwardRaycastRange);

		ChildAdded.Connect(OnChildAdded);
		ChildRemoved.Connect(OnChildRemoved);

		RecalculateNametagOffset();

		// Force these to always be on
		SetProcess(true);
		SetPhysicsProcess(true);
	}

	public override void InitOverrides()
	{
		Anchored = false;
	}

	public override void PreDelete()
	{
		ChildAdded.Disconnect(OnChildAdded);
		ChildRemoved.Disconnect(OnChildRemoved);
		_navAgent?.NavigationFinished -= OnNavFinished;
		base.PreDelete();
	}

	private void OnChildAdded(Instance n)
	{
		if (n is Tool t)
		{
			// GSB: the "equip" message can come before the tool itself and then runs out of time. A tool in the hand is a held tool.
			HoldingTool ??= t;
			InternalAttachTool(t);
		}
	}

	private void OnChildRemoved(Instance n)
	{
		if (n is Tool)
		{
			if (n == _holdingTool)
			{
				HoldingTool = null;
			}
			InternalDetachTool();
		}
	}

	public override void Ready()
	{
		if (Root.IsLegacyWorld && Character == null && !PendingProps.Contains(nameof(Character)))
		{
			// Create default character on legacy world. If character is not set
			Root.Insert.InitializeDefaultNPC(this);

			if (Character is GoScriptBuildModel goscriptbuildn)
			{
				if (_pendingHeadColor.HasValue)
				{
					goscriptbuildn.HeadColor = _pendingHeadColor.Value;
					_pendingHeadColor = null;
				}
				if (_pendingTorsoColor.HasValue)
				{
					goscriptbuildn.TorsoColor = _pendingTorsoColor.Value;
					_pendingTorsoColor = null;
				}
				if (_pendingLeftArmColor.HasValue)
				{
					goscriptbuildn.LeftArmColor = _pendingLeftArmColor.Value;
					_pendingLeftArmColor = null;
				}
				if (_pendingRightArmColor.HasValue)
				{
					goscriptbuildn.RightArmColor = _pendingRightArmColor.Value;
					_pendingRightArmColor = null;
				}
				if (_pendingLeftLegColor.HasValue)
				{
					goscriptbuildn.LeftLegColor = _pendingLeftLegColor.Value;
					_pendingLeftLegColor = null;
				}
				if (_pendingRightLegColor.HasValue)
				{
					goscriptbuildn.RightLegColor = _pendingRightLegColor.Value;
					_pendingRightLegColor = null;
				}
				if (_pendingFaceID.HasValue)
				{
					goscriptbuildn.FaceID = _pendingFaceID.Value;
					_pendingFaceID = null;
				}
			}
		}

		if (IsSitting && SittingIn != null)
		{
			InternalSit(SittingIn);
		}

		if (HoldingTool != null)
		{
			InternalAttachTool(HoldingTool);
		}

		RecalculateNametagOffset();
		base.Ready();
	}

#if CREATOR
	public override void CreatorInserted()
	{
		Root.Insert.InitializeDefaultNPC(this);
		base.CreatorInserted();
	}
#endif

	private void RecalculateNametagOffset()
	{
		if (Nametag == null || !Nametag.IsInsideTree()) { return; }
		Nametag.Position = NametagOffset + _fixedNametagOffset;
	}

	private static Vector3 SetAxisOf(Vector3 v, Vector3 axis, float value)
	{
		return v.Slide(axis) + value * axis;
	}

	/// <summary>A character this near its target (studs) no longer turns toward it.</summary>
	public const float ArrivedWithin = 0.25f;

	/// <summary>How fast to walk toward a target so that this step does not go past it. Public for tests.</summary>
	public static float ArrivalSpeed(float walkSpeed, float distance, float delta) =>
		delta > 0f && float.IsFinite(distance) ? Math.Min(walkSpeed, distance / delta) : walkSpeed;

	public override void PhysicsProcess(double delta)
	{
		base.PhysicsProcess(delta);

		if (Root == null || IsDeleted) return;
		GoScriptBuild.Weapons.ShotView.Record(this); // GSB: a shot meets a character where the shooter saw it
		if (Anchored || IsHidden) return;
		if (!Root.IsLoaded) return;

		// Only enable physics in client mode
		if (Root.SessionType != World.SessionTypeEnum.Client) return;

		// Kill player if fall off the map
		if (Position.Y < Root.Environment.PartDestroyHeight)
		{
			if (this is Player player)
			{
				if (Root.Network.IsServer || player.IsLocal) Kill();
			}
			else if ((Root.Network.IsServer || !ExistInNetwork) && IsNetworkReady)
			{
				Delete();
				return;
			}
		}

		if (IsSitting)
		{
			if (SittingIn == null) return;

			SetSeatCollisionException((SittingIn.PhysicalRoot ?? SittingIn).GDNode);

			if (Root.Network.IsServer)
			{
				SetGlobalPosition(SittingIn.Position + SeatOffset.Y * Up);
				if (SittingIn.SitDirectionLocked)
				{
					GDNode3D.GlobalBasis = new(SittingIn.Quaternion);
				}
				else
				{
					GDNode3D.GlobalBasis = new(new Quaternion(Up, SittingIn.Up) * Quaternion);
				}
				return;
			}

			if (!OverrideNetworkTransform)
			{
				InternalSit(SittingIn);
			}
			else
			{
				ApplySitPose();
			}

			Velocity = Vector3.Zero;
			if (this is Player rider) GoScriptBuild.Net.NearFirst.Holds(rider); // GSB: stops the vehicle at ground that is still loading
			FollowSeat();
			Character?.PlayIdle();
			return;
		}

		if (MovementMode == PlayerMovementModeEnum.Scripted) return;
		if (this is Player plr && !plr.IsLocal) return;
		if (this is Player waiting && GoScriptBuild.Net.NearFirst.Holds(waiting)) // GSB: no ground here yet
		{
			CharacterVelocity = CharBody3D.Velocity = Vector3.Zero;
			return;
		}

		if (Root.Network.LocalPeerID != NetworkAuthority && ExistInNetwork) return;
		if (IsDead)
		{
			// Keep the controller swept against world geometry even during a death clip.
			CharBody3D.Velocity = CharacterVelocity.Project(Vertical) + Root.Environment.Gravity * (float)delta;
			GoScriptBuild.Avatar.TrunkOnly.Slide(this); // GSB: arms may be left out
			CharacterVelocity = CharBody3D.Velocity;
			UpdateVelocityInternal(CharacterVelocity);
			return;
		}

		if (!GoScriptBuild.Pacing.NpcPace.Due(this, ref delta)) return; // GSB: away from every player a character moves less often
		if (CharBody3D != null)
		{
			bool isOnFloor = CharBody3D.IsOnFloor();

			if (isOnFloor)
			{
				_timeSinceGrounded = 0f;
			}
			else
			{
				_timeSinceGrounded += (float)delta;
			}

			bool isOnCeiling = CharBody3D.IsOnCeiling();
			bool playerNPCOverride = this is Player p && !p.CanMove;

			CharacterModel.CharacterModelStateEnum finalState = CharacterModel.CharacterModelStateEnum.Idle;
			Vector3? walkTarget = null;
			float animSpeed = 1;

			if (MoveTarget != null)
			{
				walkTarget = MoveTarget.GetGlobalPosition();
			}

			if (_navAgent != null)
			{
				// Adjust Nav agent position in-case of unstable vertical changes
				_navAgentContainer?.Position = isOnFloor ? NavigationServer3D.MapGetClosestPoint(Root.World3D.NavigationMap, GetGlobalPosition()) : GetGlobalPosition();
				walkTarget = _navAgent.GetNextPathPosition();
			}

			if (walkTarget.HasValue)
			{
				Vector3 way = (walkTarget.Value - GetGlobalPosition()).Slide(Vertical);
				Vector3 dir = way.Normalized();
				float distanceToTarget = way.Length();
				// GSB: the last step ends at the target. Do-Not-Break: at full speed a character that was there went past it, turned
				// round and came back, over and over, until a script gave it another target.
				float speed = _navAgent == null ? ArrivalSpeed(WalkSpeed, distanceToTarget, (float)delta) : WalkSpeed;
				CharacterVelocity = (dir * speed).Slide(Vertical) + CharacterVelocity.Project(Vertical);
				// Apply rotation by move direction
				Vector3 a = new Quaternion(Up, Vertical) * Forward;
				float angle = Mathf.Asin(Mathf.Clamp(a.Cross(dir).Dot(Vertical), -1, 1));
				if (a.Dot(dir) < 0) angle = Mathf.Pi - angle;
				if (angle > Mathf.Pi) angle -= Mathf.Tau;
				if (distanceToTarget > ArrivedWithin) Quaternion = new Quaternion(Vertical, angle * MathUtils.ExpDecay((float)delta, BodyRotateLerp)) * Quaternion;

				if (distanceToTarget > 0.5f)
				{
					finalState = CharacterModel.CharacterModelStateEnum.Walking;
					animSpeed = WalkSpeed / 8;
					TryStepUp();
				}
			}
			else if (this is not Player || playerNPCOverride)
			{
				CharacterVelocity = CharacterVelocity.Project(Vertical);
			}

			if (!isOnFloor)
			{
				finalState = CharacterModel.CharacterModelStateEnum.Jumping;
			}

			if (this is not Player || playerNPCOverride)
			{
				Character?.SetState(finalState);
				Character?.SetAnimSpeed(animSpeed);
			}

			// Apply gravity
			if (!isOnFloor)
			{
				CharacterVelocity += Vertical * (Root.Environment.Gravity.Dot(Vertical) * (float)delta);
			}
			else if (isOnFloor && CharacterVelocity.Dot(Vertical) < 0)
			{
				// Cancel downward velocity when on floor
				CharacterVelocity = CharacterVelocity.Slide(Vertical);
			}

			// Prevent sticking
			if (isOnCeiling && CharacterVelocity.Dot(Vertical) > 0)
			{
				CharacterVelocity = CharacterVelocity.Slide(Vertical);
			}

			UpdateVelocityInternal(CharacterVelocity);
			if (this is not Player)
			{
				GoScriptBuild.Pacing.NpcPace.Move(this, CharBody3D, Velocity); // GSB: one move covers the steps it stands for
			}

			if (isOnFloor != _lastOnFloorState)
			{
				_lastOnFloorState = isOnFloor;

				// On floor change
				if (isOnFloor)
				{
					_coyoteUsed = false;
					Landed.Invoke();
				}
				else
				{
					LeftGround.Invoke();
				}
			}
		}
	}

	[ScriptMethod]
	public void Move(Vector3 velo)
	{
		CharacterVelocity = velo;
		UpdateVelocityInternal(CharacterVelocity);
		CharBody3D.Velocity = Velocity;
		GoScriptBuild.Avatar.TrunkOnly.Slide(this); // GSB: arms may be left out
		CharacterVelocity = CharBody3D.Velocity;
		UpdateVelocityInternal(CharacterVelocity);
	}

	[ScriptMethod]
	public void Kill()
	{
		Health = 0;
		RpcId(1, nameof(NetKill));
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable)]
	private void NetKill()
	{
		Health = 0;
	}

	private void TriggerNPCDead()
	{
		if (IsDead) return;
		if (Root.SessionType != World.SessionTypeEnum.Client) return;
		// Do not anchor the body. Anchoring kept a death in mid-air (the corpse floated and
		// never reached the floor). The ragdoll and gravity now lay it down.
		OverrideCanCollide = true;
		OverrideCanCollideTo = true;
		if (Root.Network == null || Root.Network.IsServer || NetworkAuthority == Root.Network.LocalPeerID)
		{
			Unsit(false);
		}
		UpdateCollision();

		Character?.Animator?.StopAnimation();
		Character?.Animator?.StopOneShotAnimation();

		if (this is not Player && Character is GoScriptBuildModel ptmodel)
		{
			// GSB: the rig every avatar has; the old one only where a model still brings its own.
			if (!GoScriptBuild.Avatar.AvatarRagdoll.TryStart(this, ptmodel)) ptmodel.StartRagdoll(Velocity);
		}
		IsDead = true;
		Died.Invoke();
	}

	[ScriptMethod]
	public bool TryStepUp()
	{
		if (CharBody3D == null)
		{
			return false;
		}

		if (!CharBody3D.IsOnFloor())
		{
			return false;
		}

		if (!CharBody3D.IsOnWall()) return false; // GSB: only an upright face can be a step; open ground needs no test

		int slideCount = CharBody3D.GetSlideCollisionCount();

		if (slideCount <= 0)
		{
			return false;
		}

		Vector3 desiredVelocity = Velocity;
		Vector3 desiredXZ = desiredVelocity.Slide(Vertical);
		if (desiredXZ.LengthSquared() < 0.0001f)
		{
			return false;
		}

		float groundAltitude;
		{
			KinematicCollision3D downHit = new();
			bool hasGround = CharBody3D.TestMove(CharBody3D.GlobalTransform, Vertical * -(StepHeight + 0.05f), downHit, 0.001f, true);
			if (!hasGround)
			{
				return false;
			}

			groundAltitude = downHit.GetPosition().Dot(Vertical);
		}

		const float stepSearchOvershoot = 0.05f;

		PhysicsDirectSpaceState3D spaceState = World.Current!.World3D.DirectSpaceState;
		PhysicsRayQueryParameters3D parameters = new()
		{
			Exclude = [CharBody3D.GetRid()],
			CollideWithAreas = false,
			CollideWithBodies = true,
		};

		for (int slideIdx = 0; slideIdx < slideCount; slideIdx++)
		{
			KinematicCollision3D stepTest = CharBody3D.GetSlideCollision(slideIdx);
			int collisionCount = stepTest.GetCollisionCount();
			for (int collisionIdx = 0; collisionIdx < collisionCount; collisionIdx++)
			{
				Vector3 n = stepTest.GetNormal(collisionIdx);
				if (Mathf.Abs(n.Dot(Vertical)) >= 0.01f)
				{
					continue;
				}

				Vector3 p = stepTest.GetPosition(collisionIdx);
				if (p.Dot(Vertical) - groundAltitude >= StepHeight)
				{
					continue;
				}

				float stepHeight = p.Dot(Vertical) + StepHeight + 0.0001f;
				Vector3 stepTestDir = (-n).Slide(Vertical).Normalized() * stepSearchOvershoot;
				Vector3 origin = SetAxisOf(p, Vertical, stepHeight) + stepTestDir;
				Vector3 direction = Vertical * -StepHeight;

				parameters.From = origin;
				parameters.To = origin + direction;

				Dictionary result = spaceState.IntersectRay(parameters);

				if (result.Count == 0)
				{
					continue;
				}

				Vector3 hitPos = result["position"].AsVector3();

				Vector3 stepUpPoint = SetAxisOf(p, Vertical, hitPos.Dot(Vertical) + 0.01f) + stepTestDir;
				Vector3 stepUpPointOffset = stepUpPoint - SetAxisOf(p, Vertical, groundAltitude);

				CharBody3D.GlobalPosition += stepUpPointOffset;
				CharBody3D.Velocity = desiredVelocity;

				return true;
			}
		}

		return false;
	}

	[ScriptMethod]
	public virtual void Jump()
	{
		bool canJump = (CharBody3D.IsOnFloor() || (!_coyoteUsed && _timeSinceGrounded <= CoyoteTime)) && JumpPower > 0;
		bool playJumpSound = false;
		if (canJump)
		{
			_coyoteUsed = true;
			CharacterVelocity = SetAxisOf(CharacterVelocity, Vertical, JumpPower);
			playJumpSound = true;
			Jumped.Invoke();
		}
		if (IsSitting)
		{
			playJumpSound = true;
			Unsit();
		}
		if (playJumpSound && JumpSound != null && !JumpSound.Playing)
		{
			JumpSound?.Play();
		}
	}

	[ScriptMethod]
	public void Sit(Seat seat)
	{
		Rpc(nameof(NetSit), seat.NetworkedObjectID);
	}

	[ScriptMethod]
	public void Unsit(bool addForce = true)
	{
		Seat? leftSeat = SittingIn;
		Rpc(nameof(NetJumpFromSeat));

		// Reset rotation
		Quaternion = new Quaternion(Up, Vertical) * Quaternion;

		if (addForce)
		{
			if (leftSeat != null && GoScriptBuild.Vehicles.VehicleCrew.PlaceAfterExit(this, leftSeat)) return; // GSB: out beside a vehicle
			Position += SeatOffset * 2;
		}
	}

	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable, CallLocal = true)]
	private async void NetSit(string seatID)
	{
		Seat? seat = (Seat?)await Root.WaitForNetObjectAsync(seatID);

		if (seat != null)
		{
			InternalSit(seat);
		}
	}

	private void InternalSit(Seat seat)
	{
		if (IsSitting && SittingIn != null && !ReferenceEquals(SittingIn, seat))
		{
			SittingIn.Occupant = null;
			SittingIn.InvokeVacated(this);
		}
		IsSitting = true;
		OverrideNetworkTransform = true;
		SetPhysicsProcess(true);
		SittingIn = seat;
		SetSeatCollisionException((seat.PhysicalRoot ?? seat).GDNode);
		seat.Occupant = this;
		seat.InvokeSat(this);
		ApplySitPose();
		Seated.Invoke(seat);
	}

	internal void FollowSeat()
	{
		if (!IsSitting || SittingIn == null) return;

		Position = SittingIn.Position + SeatOffset.Y * Up;
		if (SittingIn.SitDirectionLocked)
		{
			Quaternion = SittingIn.Quaternion;
		}
		else
		{
			Quaternion = new Quaternion(Up, SittingIn.Up) * Quaternion;
		}
	}

	private void SetSeatCollisionException(Node? node)
	{
		if (ReferenceEquals(_seatCollisionNode, node)) return;

		if (_seatCollisionNode != null && Node.IsInstanceValid(_seatCollisionNode))
		{
			CharBody3D.RemoveCollisionExceptionWith(_seatCollisionNode);
		}

		_seatCollisionNode = node;

		if (node != null)
		{
			CharBody3D.AddCollisionExceptionWith(node);
		}
	}

	private void ApplySitPose()
	{
		if (Character == null || ReferenceEquals(_sitPoseModel, Character))
		{
			return;
		}

		_sitPoseModel = Character;
		Character.SetBlendValue(CharacterModel.CharacterModelBlendEnum.Sitting, 1);
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable, CallLocal = true)]
	private void NetJumpFromSeat()
	{
		if (IsSitting)
		{
			// Unsit the NPC
			IsSitting = false;
			OverrideNetworkTransform = false;
			_sitPoseModel = null;
			if (!GoScriptBuild.Vehicles.VehicleCrew.HoldApart(this, SittingIn, () => SetSeatCollisionException(null))) SetSeatCollisionException(null); // GSB: solid to the vehicle again only once clear of its hull

			if (SittingIn != null)
			{
				Seat seat = SittingIn;
				seat.Occupant = null;
				seat.InvokeVacated(this);
				SittingIn = null;
				Unseated.Invoke(seat);
			}

			Character?.SetBlendValue(CharacterModel.CharacterModelBlendEnum.Sitting, 0);
		}
	}

	[ScriptMethod]
	public void EquipTool(Tool tool)
	{
		if (IsDead) return;
		// Check if tool is already held
		if (HoldingTool != null)
		{
			if (this is Player plr)
			{
				plr.UnequipTool();
			}
			else
			{
				DropTool();
			}
		}

		Rpc(nameof(NetEquipTool), tool.NetworkedObjectID);
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable, CallLocal = true)]
	private async void NetEquipTool(string networkID)
	{
		NetworkedObject? netObj = await Root.WaitForNetObjectAsync(networkID);

		if (netObj == null) { return; }

		Tool tool = (Tool)netObj;

		if (tool != null)
		{
			HoldingTool = tool;

			// If is authority, attach the tool
			if (HasAuthority)
			{
				tool.Holder = this;
				tool.Parent = this;
			}

			tool.InvokeEquipped();

			// Trigger Fish Overhand Idle when holding a tool
			if (Character is GoScriptBuildModel gsb)
				gsb.SetHoldingTool(true);
		}
	}

	/// <summary>
	/// Attach tool to hand
	/// </summary>
	/// <param name="tool"></param>
	private async void InternalAttachTool(Tool tool)
	{
		tool.Holder = this;

		if (_toolRemoteTransform != null && Node.IsInstanceValid(_toolRemoteTransform))
		{
			_toolRemoteTransform.QueueFree();
		}

		RemoteTransform3D rt = _toolRemoteTransform = new()
		{
			UpdatePosition = true,
			UpdateRotation = true,
			UpdateScale = false
		};

		if (Character != null)
		{
			Dynamic attachment = Character.GetAttachment(CharacterModel.CharacterAttachmentEnum.HandRight);
			attachment.GDNode.AddChild(rt, @internal: Node.InternalMode.Back);
		}

		// stick and stones
		// this is needed because GetPath doesn't update when it entered tree
		await Globals.Singleton.WaitFrame();
		if (!Node.IsInstanceValid(rt) || tool.IsDeleted) return;
		rt.Position = new Vector3(0, 0, 0);
		rt.RotationDegrees = new Vector3(0, -90, -90);
		rt.UpdateScale = false;
		rt.RemotePath = rt.GetPathTo(tool.GDNode);
	}

	internal void InternalDetachTool()
	{
		if (_toolRemoteTransform != null && Node.IsInstanceValid(_toolRemoteTransform))
		{
			_toolRemoteTransform?.QueueFree();
		}

		Character?.SetBlendValue(CharacterModel.CharacterModelBlendEnum.ToolHoldRight, 0);
	}

	[ScriptMethod, ScriptLegacyMethod("DropTools")]
	public void DropTool()
	{
		if (HoldingTool != null)
		{
			Tool tool = HoldingTool;
			if (this is Player plr)
			{
				plr.UnequipTool();
			}
			Rpc(nameof(NetDropTool), tool.NetworkedObjectID);
		}
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable, CallLocal = true)]
	private async void NetDropTool(string id)
	{
		Tool? tool = (Tool?)await Root.WaitForNetObjectAsync(id);

		if (tool != null && tool.Droppable)
		{
			tool.Reparent(Root.Environment);
			InternalDetachTool();
			tool.InvokeDropped();
		}
	}

	[ScriptMethod]
	public void LoadAppearance(int userID)
	{
		if (Character is GoScriptBuildModel ptm)
		{
			ptm.LoadAppearance(userID, Root.PlayerDefaults.LoadAppearanceTools);
		}
	}

	[ScriptMethod]
	public void ClearAppearance()
	{
		if (Character is GoScriptBuildModel ptm)
		{
			ptm.ClearAppearance();
		}
	}

	// The built-in guest shirt and pants, with no website account. Used by the local
	// play test so the test player always has clothing to test.
	[ScriptMethod]
	public void LoadGuestAppearance()
	{
		if (Character is GoScriptBuildModel ptm)
		{
			ptm.LoadGuestAppearance();
		}
	}

	[ScriptMethod]
	public void SetNavDestination(Vector3 pos)
	{
		MoveTarget = null;
		if (_navAgent == null)
		{
			_navAgentContainer = new()
			{
				TopLevel = true,
			};
			Quaternion q = Quaternion;
			Quaternion = Quaternion.Identity;
			_navAgent = new()
			{
				PathDesiredDistance = NavigationDistance,
				TargetDesiredDistance = 0.5f,
				PathMaxDistance = 3f,
			};
			Quaternion = q;

			_navAgentContainer.AddChild(_navAgent);
			GDNode3D.AddChild(_navAgentContainer);
			if (Globals.IsInGDEditor)
			{
				_navAgent.DebugEnabled = true;
			}

			_navAgent.NavigationFinished += OnNavFinished;
			NavDestinationReached = false;
		}
		_navAgent.TargetPosition = pos;
	}

	private void OnNavFinished()
	{
		_navAgentContainer?.QueueFree();
		_navAgentContainer = null;
		_navAgent = null;
		NavDestinationReached = true;
		NavFinished.Invoke();
	}

	[ScriptMethod]
	public void Respawn()
	{
		Health = MaxHealth;
		Anchored = false;
		StandUpAgain();
		if (Character is GoScriptBuildModel ptmodel)
		{
			ptmodel.StopRagdoll();
		}
		CharacterVelocity = Vector3.Zero;
	}

	/// <summary>GSB: alive again on this screen: no longer dead, the limp body gone, colliding as it is set to.</summary>
	private void StandUpAgain()
	{
		IsDead = false;
		if (Character is GoScriptBuildModel model) GoScriptBuild.Avatar.AvatarRagdoll.Stop(model);
		OverrideCanCollide = false;
		UpdateCollision();
	}

	[ScriptMethod]
	public void TakeDamage(float dmg)
	{
		Health -= dmg;
	}

	[ScriptMethod]
	public void Heal(float amount)
	{
		Health += amount;
	}

	[ScriptEnum]
	public enum PlayerMovementModeEnum
	{
		Default,
		Scripted
	}
}
