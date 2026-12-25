// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using GoScriptBuild.Client.UI.Chat;
#if CREATOR
#endif
using GoScriptBuild.Datamodel.Services;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Scripting;
using GoScriptBuild.Networking;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using GoScriptBuild.Utils.DTOs;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GoScriptBuild.Providers.PlayerMovement;

namespace GoScriptBuild.Datamodel;

[ExplorerExclude]
public sealed partial class Player : NPC
{
	private const double MaxAFKTime = 60 * 15;
	private const float CameraHeight = 3.4f; // GSB: the eyes; it was 2, inside the chest
	public const string BubbleChatScene = "res://scenes/client/spatial/chat/bubble_chat.tscn";
	public const string BadgeImageDirPath = "res://assets/textures/client/ui/playerlist/badges/";
	private static readonly Dictionary<string, string> _badgePathCache = [];
	private bool _isReady = false;
	internal bool ClimbDebounce = false;
	internal bool JustFinishedClimbing = false;
	internal bool IsMoving = false;
	internal IPlayerMovement? PlayerMovement;
	internal Vector3 LastVelocity;
	internal Vector3 ExternalVelocity;

	private float _respawnTime = 5.0f;
	private bool _canMove = true;
	private bool _canJumpWhileClimbing = true;
	private float _sprintSpeed;
	private float _stamina = 0;
	private float _maxStamina = 3;
	private bool _useStamina = true;
	private float _staminaRegen = 1.2f;
	private float _staminaBurn = 1.2f;
	private bool _keepInventory = false;
	private bool _useHeadTurning = false;
	private int _userID;
	private bool _useBubbleChat = true;
	private bool _chatBubbleVisible = true;
	private bool _autoLoadAppearance = true;
	private bool _allowAnimationWhileMoving = false;
	private PlayerRotationModeEnum _rotationMode = PlayerRotationModeEnum.Automatic;
	private Team? _team;
	private Color _chatColorBeforeTeam;

	internal bool SprintOverride = false;
	internal bool SprintHoldAgain = false;

	private double _afkTimer;

	internal bool teleporting = false;

	private BubbleChat _bubbleChat = null!;
	private RemoteTransform3D _remoteCamAttach = null!;
	internal Dynamic CamAttach = null!;
	private Physical? _mouseHoveringOn;
	private Physical? _grabbing;

	/// <summary>This player's game has every file of the map (told by the game; decides only what it simulates).</summary>
	internal bool HasAllFiles;
	private Vector3 DefaultSpawnLocation = new(0, 5, 0);
	internal event Action<APIUserInfo>? UserInfoReady;

#if CREATOR
	private bool _spawnedAtCreatorPos = false;
	private bool _spawnedAtCreatorRot = false;
#endif

	// internal peer ID
	[SyncVar]
	public int PeerID { get; set; }

	[SyncVar]
	public bool CanChat { get; set; } = false;

	[SyncVar]
	public bool IsAgeRestricted { get; set; } = false;

	internal APIUserInfo? UserInfo { get; private set; }

	[ScriptProperty]
	public GSBSignal<string> Chatted { get; private set; } = new();

	[ScriptProperty]
	public GSBSignal<Stat, object?> StatChanged { get; private set; } = new();

	[ScriptProperty]
	public GSBSignal<Team?> TeamChanged { get; private set; } = new();

	[ScriptProperty]
	public GSBSignal Respawned { get; private set; } = new();

	[ScriptProperty]
	public GSBSignal<Physical> Grabbed { get; private set; } = new();

	[ScriptProperty]
	public GSBSignal<Physical> Ungrabbed { get; private set; } = new();

	[SyncVar, ScriptProperty]
	public int UserID
	{
		get => _userID;
		internal set
		{
			_userID = value;
			if (_userID != 0)
			{
				FetchUserInfo();
			}
		}
	}

	[SyncVar, ScriptProperty]
	public string Bio { get; set; } = "";

	[Editable, ScriptProperty]
	public bool CanMove
	{
		get => _canMove;
		set
		{
			_canMove = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public float SprintSpeed
	{
		get => _sprintSpeed;
		set
		{
			_sprintSpeed = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty, SyncVar(Unreliable = true, AllowAuthorWrite = true)]
	public float Stamina
	{
		get => _stamina;
		set
		{
			_stamina = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public float MaxStamina
	{
		get => _maxStamina;
		set
		{
			_maxStamina = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty, ScriptLegacyProperty("StaminaEnabled")]
	public bool UseStamina
	{
		get => _useStamina;
		set
		{
			_useStamina = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public float StaminaRegen
	{
		get => _staminaRegen;
		set
		{
			_staminaRegen = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public float StaminaBurn
	{
		get => _staminaBurn;
		set
		{
			_staminaBurn = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public float RespawnTime
	{
		get => _respawnTime;
		set
		{
			_respawnTime = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public bool KeepInventory
	{
		get => _keepInventory;
		set
		{
			_keepInventory = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public bool UseHeadTurning
	{
		get => _useHeadTurning;
		set
		{
			_useHeadTurning = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public bool UseBubbleChat
	{
		get => _useBubbleChat;
		set
		{
			_useBubbleChat = value;
			UpdateChatBubbleVisibility();
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public bool AutoLoadAppearance
	{
		get => _autoLoadAppearance;
		set
		{
			_autoLoadAppearance = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public bool AllowAnimationWhileMoving
	{
		get => _allowAnimationWhileMoving;
		set
		{
			_allowAnimationWhileMoving = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public Team? Team
	{
		get => _team;
		set
		{
			var old = _team;
			_team = value;
			if (_team != old)
			{
				TeamChanged.Invoke(_team);
				Root.Teams.DispatchTeamUpdate();
				if (value != null)
				{
					_chatColorBeforeTeam = ChatColor;
					ChatColor = value.Color;
				}
				else
					ChatColor = _chatColorBeforeTeam;
			}
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public PlayerRotationModeEnum RotationMode
	{
		get => _rotationMode;
		set
		{
			_rotationMode = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public bool ChatBubbleVisible
	{
		get => _chatBubbleVisible;
		set
		{
			_chatBubbleVisible = value;
			UpdateChatBubbleVisibility();
			OnPropertyChanged();
		}
	}

	private void UpdateChatBubbleVisibility()
	{
		_bubbleChat.Visible = _useBubbleChat && _chatBubbleVisible;
	}

	[ScriptProperty]
	public Physical? Grabbing => _grabbing;

	public void SetGrabbing(Physical phy)
	{
		_grabbing = phy;
		Grabbed.Invoke(phy);
	}

	public void ReleaseGrabbing()
	{
		Ungrabbed.Invoke(_grabbing);
		_grabbing = null;
	}

	[ScriptProperty]
	public int NetworkPing { get; private set; }

	[ScriptProperty, SyncVar]
	public bool IsAdmin { get; internal set; }

	[ScriptProperty, SyncVar]
	public bool IsCreator { get; internal set; }

	[ScriptProperty, SyncVar]
	public string UserRoleClass { get; internal set; } = "";

	// Website role (founder, developer, moderator, creator, member) and Builders Pass tier.
	// Both come from the site, so every player sees the same badges.
	[ScriptProperty, SyncVar]
	public string UserRole { get; internal set; } = "";

	[ScriptProperty, SyncVar]
	public int PassTier { get; internal set; } = 0;

	[ScriptProperty, SyncVar]
	public Color ChatColor { get; set; } = new(1, 1, 1);

	private static readonly Color[] ChatColorPalette =
		[
			Color.FromHtml("#4e9aa8"),
			Color.FromHtml("#00a86b"),
			Color.FromHtml("#4b3f69"),
			Color.FromHtml("#d8ad39"),
			Color.FromHtml("#d6c69a"),
			Color.FromHtml("#26A69A"),
			Color.FromHtml("#7CB342"),
			Color.FromHtml("#5C6BC0"),
			Color.FromHtml("#FB7EFD"),
			Color.FromHtml("#54A0FF"),
			Color.FromHtml("#5F27CD"),
			Color.FromHtml("#01A3A4"),
			Color.FromHtml("#F368E0"),
			Color.FromHtml("#FF9F43"),
			Color.FromHtml("#1DD1A1"),
			Color.FromHtml("#48DBFB"),
			Color.FromHtml("#AB47BC"),
			Color.FromHtml("#42A5F5"),
			Color.FromHtml("#66BB6A"),
			Color.FromHtml("#FFA726"),
			Color.FromHtml("#8D6E63"),
			Color.FromHtml("#78909C"),
			Color.FromHtml("#D4E157"),
			Color.FromHtml("#B39DDB"),
		];

	public static Color ChatColorFromUserID(int userID)
	{
		return ChatColorPalette[userID % ChatColorPalette.Length];
	}

	/// <summary>Name colour for website staff roles and Builders Pass tiers.</summary>
	public static Color GetNametagColor(Player player)
	{
		return player.UserRole switch
		{
			"founder" => Color.FromHtml("#f6c945"),
			"developer" => Color.FromHtml("#b98bff"),
			"moderator" => Color.FromHtml("#66b3ff"),
			_ => player.PassTier switch
			{
				1 => Color.FromHtml("#9fb3c8"),
				2 => Color.FromHtml("#3fd48d"),
				3 => Color.FromHtml("#f0a54a"),
				_ => Colors.White
			}
		};
	}

	public static string GetBadgeIconPath(Player player)
	{
		string badgeName = player.UserRole switch
		{
			"founder" => "founder",
			"developer" => "developer",
			"moderator" => "moderator",
			_ => player.PassTier switch
			{
				1 => "pass_builder",
				2 => "pass_builder_pro",
				3 => "pass_builder_enterprise",
				_ => player.IsCreator ? "verified-creator"
					: player.UserRoleClass == "Creator" ? "verified-creator"
					: player.IsAdmin ? "admin"
					: player.UserRoleClass == "Staff" ? "admin"
					: ""
			}
		};

		if (string.IsNullOrEmpty(badgeName))
			return "";

		if (_badgePathCache.TryGetValue(badgeName, out string? cached))
			return cached;

		string path = BadgeImageDirPath.PathJoin(badgeName + ".png");
		string result = ResourceLoader.Exists(path) ? path : "";
		_badgePathCache[badgeName] = result;
		return result;
	}

	[ScriptProperty, Attributes.Obsolete("Use Input.IsInputFocused instead")]
	public bool IsInputFocused => Root.Input.IsInputFocused;

	[ScriptProperty]
	public bool IsLocal { get; private set; }

	[SyncVar(AllowAuthorWrite = true), ScriptProperty]
	public bool IsClimbing { get; internal set; }

	[SyncVar(AllowAuthorWrite = true), ScriptProperty]
	public Truss? ClimbingTruss { get; internal set; }

	[SyncVar(ServerOnly = true)]
	public bool IsReady
	{
		get => _isReady;
		set
		{
			bool oldVal = _isReady;
			_isReady = value;
			UpdatePlrReady();
			if (value != oldVal && value)
			{
				OnPlayerReady();
			}
			OnPropertyChanged();
		}
	}

	[ScriptProperty, SyncVar]
	public NetworkService.ClientPlatformEnum UserPlatform { get; internal set; }

	[ScriptProperty]
	public Inventory Inventory => FindChild<Inventory>("Inventory")!;

	[Attributes.Obsolete("Use Inventory instead"), ScriptProperty]
	public Inventory Backpack => Inventory;

	// Emotes visible in emote wheel
	public static readonly string[] EmoteWheelList = GoScriptBuild.Avatar.Emotes.Wheel; // GSB: our emotes

	// List of all emotes
	public static readonly string[] EmoteList = GoScriptBuild.Avatar.Emotes.Names; // GSB: our emotes

	// Oneshot emotes
	public static readonly string[] OneShotEmoteList = GoScriptBuild.Avatar.Emotes.OneShotNames; // GSB: our emotes

	public override void InitGDNode()
	{
		base.InitGDNode();
		CollisionLayers = 2;
		CollisionMask = 3;
	}

	public override void Init()
	{
		base.Init();

		Root.Input.GodotInputEvent += OnInput;

		if (Root.SessionType == World.SessionTypeEnum.Client && Root.Network.IsServer)
		{
			Inventory inventory = Globals.LoadInstance<Inventory>(Root);
			inventory.NameOverride = "Inventory";
			inventory.NetworkParent = this;
		}

		Died.Connect(OnPlayerDied);
		Root.Players.PropertyChanged.Connect(OnPlayersPropertyChanged);

		_bubbleChat = Globals.CreateInstanceFromScene<BubbleChat>(BubbleChatScene);
		_bubbleChat.TargetPlayer = this;
		ChatBubbleVisible = _useBubbleChat;
		GDNode.AddChild(_bubbleChat, @internal: Node.InternalMode.Back);
		excludedBoundNodes.Add(_bubbleChat);
	}

	public override void PreDelete()
	{
		Root.Input.GodotInputEvent -= OnInput;
		Died.Disconnect(OnPlayerDied);
		Root.Players.PropertyChanged.Disconnect<string>(OnPlayersPropertyChanged);
		PlayerMovement = null!;
		base.PreDelete();
	}

	private void OnPlayerTouched(Physical obj)
	{
		obj.InvokeTouched(this);
	}

	private void OnPlayerTouchEnded(Physical obj)
	{
		obj.InvokeTouchEnded(this);
	}

	public override void Ready()
	{
		base.Ready();
		OnPlayerReady();
	}

	private void UpdatePlrReady()
	{
		SetCollisionDisabled(!_isReady);
		GDNode3D?.Visible = _isReady;
	}

	private void SetCamRemoteAttachEnabled(bool enabled)
	{
		_remoteCamAttach.UpdatePosition = enabled;
		_remoteCamAttach.UpdateRotation = enabled;
		if (enabled == false)
		{
			CamAttach.LocalPosition = new Vector3(0, CameraHeight, 0);
		}
	}

	private void OnPlayersPropertyChanged(string propName)
	{
		if (propName == "PlayerCollisionEnabled")
		{
			UpdatePlayerCollision();
		}
	}

	private async void FetchUserInfo()
	{
		if (Root.Entry?.IsLanSession == true || Root.Entry?.IsSoloTest == true || UserID <= 0 || UserID >= 1_000_000_000)
		{
			// Name is already "Host" for the host player and "Guest N" for others
			string displayName = string.IsNullOrWhiteSpace(Name) ? "Guest " + PeerID.ToString() : Name;
			UserInfo = new() { Username = displayName, Id = UserID, IsStaff = IsAdmin };
			UserInfoReady?.Invoke(UserInfo.Value);
			return;
		}
		int requestedId = UserID;
		try
		{
			var profile = await GoScriptBuildAPI.GetUserFromID(requestedId);
			if (IsDeleted || UserID != requestedId) return;
			UserInfo = profile;
		}
		catch (System.Net.Http.HttpRequestException)
		{
			if (IsDeleted || UserID != requestedId) return;
			UserInfo = new() { Username = Name, Id = requestedId, IsStaff = IsAdmin };
		}
		if (UserInfo.HasValue)
		{
			UserInfoReady?.Invoke(UserInfo.Value);
		}
	}

	private void UpdatePlayerCollision()
	{
		if (Root.Players.PlayerCollisionEnabled)
		{
			SetCollisionMask(2, true);
		}
		else
		{
			SetCollisionMask(2, false);
		}
	}

	public override void Process(double delta)
	{
		base.Process(delta);
		NetworkInstance? net = Root.Network.NetInstance;
		if ((Root.Network.IsServer || IsLocal) && net != null && net.PeerPings.TryGetValue(Root.Network.IsServer ? PeerID : 1, out int ping))
		{
			NetworkPing = ping;
		}
		if (IsLocal && !Root.Network.IsServer)
		{
			UpdateCamera(delta);
		}
		if (!IsLocal)
		{
			if (Root.Network.IsServer && !IsSitting)
			{
				CharBody3D.Velocity = LastVelocity;
				GoScriptBuild.Avatar.TrunkOnly.Slide(this); // GSB: arms may be left out
				LastVelocity = Vector3.Zero;
				ApplyPushForce();
			}
		}

		if (!IsLocal || !IsReady)
		{
			return;
		}
	}

	private void UpdateCamera(double delta)
	{
		if (Root.Environment.CurrentCamera?.Mode != Camera.CameraModeEnum.Scripted)
		{
			GoScriptBuild.Stancing.Stances.Camera(this, CameraHeight, delta); // GSB
			Root.Environment.CurrentCamera?.CameraProcess(delta);
		}
	}

	internal void AddStaminaTick(double delta)
	{
		if (!UseStamina) { return; }
		Stamina += (float)(delta * StaminaRegen);
		if (Stamina > MaxStamina)
		{
			Stamina = MaxStamina;
		}
	}

	internal void RemoveStaminaTick(double delta)
	{
		if (!UseStamina) { return; }
		Stamina -= (float)(delta * StaminaBurn);
		if (Stamina < 0)
		{
			Stamina = 0;
		}
	}

	private void AfkTick(double delta)
	{
		// Disable AFK kick if local test
		if (Root.IsLocalTest) return;

		if (_afkTimer > MaxAFKTime)
		{
			Root.Network.DisconnectSelf("You have been kicked from the server for being inactive for too long.", NetworkService.DisconnectionCodeEnum.AFK);
			return;
		}

		_afkTimer += delta;

		if (Input.IsAnythingPressed())
		{
			_afkTimer = 0;
		}
	}

	internal void ApplyPushForce()
	{
		for (int i = 0; i < CharBody3D.GetSlideCollisionCount(); i++)
		{
			KinematicCollision3D collision = CharBody3D.GetSlideCollision(i);

			if (collision.GetCollider() is Node collider && GetNetObjFromProxy(collider) is Physical body)
			{
				// Push the rigidbody
				body.ApplyForceFromPlayer(-collision.GetNormal());
			}
		}
	}

	public override void PhysicsProcess(double delta)
	{
		base.PhysicsProcess(delta);

		if (Root.SessionType != World.SessionTypeEnum.Client || !IsLocal || !IsReady) { return; }

		if (IsDead || (Character is GoScriptBuildModel pt && pt.Ragdolling))
		{
			// ragdoll camera update
			UpdateCamera(delta);
			return;
		}
		GoScriptBuild.Spawning.EdgeSlip.Apply(this, delta); // GSB: slide off a ledge the body's middle is not over

		Environment.RayResult? ray = Root.Environment.CurrentCamera?.ScreenPointToRay(Root.Input.MousePosition, passthroughMask: 1 << 0);
		if (ray.HasValue && ray.Value.Instance is Physical p)
		{
			if (_mouseHoveringOn != p)
			{
				if (_mouseHoveringOn != null)
				{
					_mouseHoveringOn.MouseExit.Invoke();
				}
				_mouseHoveringOn = p;
				_mouseHoveringOn.MouseEnter.Invoke();
			}
		}
		else if (_mouseHoveringOn != null)
		{
			_mouseHoveringOn.MouseExit.Invoke();
			_mouseHoveringOn = null;
		}

		// The ladder walked into, or (GSB) one within reach beside or behind: a ladder can be caught from its top.
		Truss? ladder = FootFwdRaycast.IsColliding() && FootFwdRaycast.GetCollider() is Node collider ? GetNetObjFromProxy(collider) as Truss : null;
		ladder ??= GoScriptBuild.Climbing.LadderReach.Beside(this, ClimbDebounce);
		if (ladder != null) GoScriptBuild.Climbing.RungLadder.Off(this);
		bool rungs = ladder == null && GoScriptBuild.Climbing.RungLadder.Ahead(this, ClimbDebounce, FootFwdRaycast.GlobalPosition, FootFwdRaycast.GlobalBasis.Z); // GSB: a ladder built from plain parts
		if (ladder != null || rungs)
		{
			if (rungs) ClimbingTruss = null;
			if (!IsClimbing && !ClimbDebounce && (rungs || ladder!.Climbable))
			{
				ClimbingTruss = ladder;
				_canJumpWhileClimbing = false;
				IsClimbing = true;
				Character?.PlayClimb();
			}
		}
		else
		{
			// Off the end of the ladder in the air: it is not caught again for a moment (time to step onto the ledge).
			if (IsClimbing && !CharBody3D.IsOnFloor()) GoScriptBuild.Climbing.LadderReach.LetGo(this);
			EndClimb();
		}

		if (Anchored)
		{
			// just in case it's anchored cuz ragdoll
			if (Character is GoScriptBuildModel pt2 && pt2.Ragdolling == false)
			{
				UpdateCamera(delta);
			}
			AfkTick(delta);
			return;
		}

		Camera? cam = Root.Environment.CurrentCamera;

		// Apply camera modifier if enabled
		if (UseHeadTurning && cam != null && cam.Mode == Camera.CameraModeEnum.Follow && cam.Target == CamAttach)
		{
			Character?.ApplyCameraModifier(cam);
		}

		if (IsSitting)
		{
			// Add stamina while sitting
			AddStaminaTick(delta);
			UpdateCamera(delta);
			return;
		}

		if (PlayerMovement != null)
		{
			var snapshot = PlayerMovement.SampleInput(delta);
			PlayerMovement.ProcessInput(snapshot);
		}
		else
		{
			IsMoving = Velocity.Length() > 0.01f;
		}

		// Stop animation on move
		if (IsMoving && !AllowAnimationWhileMoving)
		{
			Character?.Animator?.StopAnimation();
		}
		CustomEmoteTick(); // GSB

		AfkTick(delta);

		ApplyPushForce();
	}

	internal void EndClimb()
	{
		if (!IsClimbing) { return; }
		GoScriptBuild.Climbing.RungLadder.Off(this); // GSB
		IsClimbing = false;
		JustFinishedClimbing = true;
		ClimbingTruss = null;
		Character?.SetAnimSpeed(1);
	}

	public void OnInput(InputEvent @event)
	{
		if (Root.SessionType != World.SessionTypeEnum.Client) { return; }
		if (!IsLocal || !Root.Input.IsGameFocused) { return; }
		if (Root.Input.IsPromptKey(@event)) { return; }

		if (@event.IsActionPressed("activate"))
		{
			Environment.RayResult? ray = Root.Environment.CurrentCamera?.ScreenPointToRay(Root.Input.MousePosition, passthroughMask: 1 << 1);
			if (ray.HasValue && ray.Value.Instance is Physical p)
			{
				p.InvokeClicked(this);
			}
		}

		if (@event.IsActionPressed("toggle_freecam") && (IsAdmin || IsCreator) && !CanCrouch) // GSB: Shift+C is crouching on the run where C crouches
		{
			if (Root.Environment.CurrentCamera?.Mode == Camera.CameraModeEnum.Free)
			{
				Root.Environment.CurrentCamera.Mode = Camera.CameraModeEnum.Follow;
				CanMove = true;
			}
			else
			{
				Root.Environment.CurrentCamera?.Mode = Camera.CameraModeEnum.Free;
				CanMove = false;
			}
		}

		if (IsDead) { return; }

		if (@event.IsActionPressed("jump"))
		{
			// Ignore jump command if is custom
			if (MovementMode == PlayerMovementModeEnum.Scripted) return;
			if (!CanMove) return;
			_canJumpWhileClimbing = true;
			Jump();
		}
		else if (@event.IsActionPressed("toggle_sprint"))
		{
			SprintOverride = !SprintOverride;
		}
		else if (@event.IsActionPressed("drop_tool"))
		{
			DropTool();
		}
	}

	private async void OnPlayerDied()
	{
		UnequipTool();
		Velocity = Vector3.Zero;
		// Every peer plays the bundled death clip while the server counts down to respawn.
		if (Character is GoScriptBuildModel model && !GoScriptBuild.Avatar.AvatarRagdoll.TryStart(this, model)) model.PlayDeathAnimation(); // GSB: ragdoll unless the world turned it off
		if (!Root.Network.IsServer) return; // Respawn on server only

		// A very large or zero RespawnTime in a world left the death pose on screen forever.
		// Clamp it so a player always comes back.
		await Globals.Singleton.WaitAsync(Mathf.Clamp(RespawnTime, 1f, 10f));
		if (IsDeleted) return;
		Respawn();
	}

	// Emit when network has received LocalPlayer, This can also be used to initialize localplayer
	internal void OnNetReady()
	{
		IsLocal = true;
		Nametag?.UpdateNameTag();

		CamAttach = Globals.LoadInstance<Dynamic>(Root);
		CamAttach.Name = "CameraAttachment";
		CamAttach.Parent = this;
		CamAttach.AutoUpdateNetTransform = false;

		_remoteCamAttach = new();
		Character?.GetAttachment(CharacterModel.CharacterAttachmentEnum.Head).GDNode.AddChild(_remoteCamAttach, @internal: Node.InternalMode.Back);
		_remoteCamAttach.RemotePath = _remoteCamAttach.GetPathTo(CamAttach.GDNode3D);

		SetCamRemoteAttachEnabled(false);

		Camera? cam = Root.Environment.CurrentCamera;
		if (cam == null) return;
		cam.Target = CamAttach;
		cam.UpdateCameraSelf = false;
		cam.FirstPersonEntered.Connect(OnFirstPersonEntered);
		cam.FirstPersonExited.Connect(OnFirstPersonExited);

		// Listen to touch events
		Touched.Connect(OnPlayerTouched);
		TouchEnded.Connect(OnPlayerTouchEnded);
		EnableCanTouch();

		// Disable auto update, this will be updated manually
		AutoUpdateNetTransform = false;

		if (Character is GoScriptBuildModel ptc)
		{
			ptc.RagdollStarted.Connect(OnRagdollStarted);
			ptc.RagdollStopped.Connect(OnRagdollStopped);
		}
	}

	// Emit when this player is ready, fired for everyone
	private void OnPlayerReady()
	{
		SetNetworkAuthority(PeerID);
		UpdatePlayerCollision();
		UpdatePlrReady();
	}

	private void OnRagdollStarted()
	{
		SetCamRemoteAttachEnabled(true);
	}

	private void OnRagdollStopped()
	{
		SetCamRemoteAttachEnabled(false);
	}

	internal void PlayEmote(string emoteName)
	{
		if (IsSitting || IsDead) return;
		if (PlayCustomEmote(emoteName)) return; // GSB: the world's own emotes
		if (!EmoteList.Contains(emoteName)) return;
		bool isOneShot = false;
		if (OneShotEmoteList.Contains(emoteName))
		{
			isOneShot = true;
		}

		Character?.Animator?.StopAnimation();
		Character?.Animator?.StopOneShotAnimation();

		if (isOneShot)
		{
			Character?.Animator?.PlayOneShotAnimation("emote_" + emoteName);
		}
		else
		{
			Character?.Animator?.PlayAnimation("emote_" + emoteName);
		}
	}

	internal event Action? MutedChanged;

	internal bool IsMuted
	{
		get => _isMuted;
		set
		{
			if (_isMuted == value) return;
			_isMuted = value;
			MutedChanged?.Invoke();
		}
	}

	private bool _isMuted;

	internal void InvokeChatted(string msg)
	{
		Chatted.Invoke(msg);
	}

	public override void Jump()
	{
		base.Jump();
		if (_canJumpWhileClimbing)
		{
			if (IsClimbing)
			{
				EndClimb();
				ClimbDebounce = true;
			}
		}
	}

	private void OnFirstPersonEntered()
	{
		if (Root.Environment.CurrentCamera is not { ShowBodyInFirstPerson: true } || Character is not GoScriptBuildModel) Character?.Visible = false; // GSB: or the player's own body, seen from its eyes
		ChatBubbleVisible = false;
	}

	private void OnFirstPersonExited()
	{
		Character?.Visible = true;
		ChatBubbleVisible = true;
	}

	[ScriptMethod]
	public async Task<bool> IsInGuildAsync(int guildID)
	{
		return (await GoScriptBuildAPI.GetGuildMember(guildID, UserID)).HasValue;
	}

	[ScriptMethod]
	public async Task<int> GetRankInGuildAsync(int guildID)
	{
		return (await GoScriptBuildAPI.GetGuildMember(guildID, UserID))?.RankOrder ?? 0;
	}

	[ScriptMethod]
	public async Task<string> GetRoleInGuildAsync(int guildID)
	{
		var membership = await GoScriptBuildAPI.GetGuildMember(guildID, UserID);
		return membership?.RoleName ?? membership?.Role ?? "Guest";
	}

	[ScriptMethod]
	public async Task<string> GetGuildRelationAsync(int guildID, int targetGuildID)
	{
		if (guildID <= 0 || targetGuildID <= 0) throw new ArgumentOutOfRangeException(nameof(guildID));
		var guild = await GoScriptBuildAPI.GetGuildFromID(guildID);
		if (guild.Allies?.Any(relation => relation.Id == targetGuildID) == true) return "ally";
		if (guild.Enemies?.Any(relation => relation.Id == targetGuildID) == true) return "enemy";
		return "neutral";
	}

	public async Task WarpToSpawnPoint()
	{
		if (Root.Environment.SpawnPoints.Count > 0)
		{
			Entity spawnpoint = ArrayUtils.GetRandom(Root.Environment.SpawnPoints);
			// Always stand upright and above the spawn part. A spawn part that is rotated
			// (or has a sideways Up axis) used to spawn players lying on their face.
			// Feet just above the top face of the spawn part (no drop, no floating).
			Position = GoScriptBuild.Spawning.SpawnPlacement.Place(this, spawnpoint.Position + Vector3.Up * (spawnpoint.Size.Y / 2 + 0.1f)); // GSB: feet, not the body's middle, on the spawn
			// Keep only the yaw of the original spawn rotation; roll and pitch would lay the player down.
			Quaternion spawnRotation = new Quaternion(spawnpoint.Up, Vertical) * spawnpoint.Quaternion;
			Quaternion = new Quaternion(Vector3.Up, spawnRotation.GetEuler().Y);
		}
		else
		{
			Position = GoScriptBuild.Spawning.SpawnPlacement.Place(this, DefaultSpawnLocation); // GSB: lifted out of terrain
			Quaternion = new Quaternion(Vector3.Up, Vertical);
		}

		// Spawn at custom position and rotation
#if CREATOR
		if (Root.Entry != null && Root.Entry.DebugSpawnPos != null && Root.Entry.DebugSpawnRot != null)
		{
			if (!_spawnedAtCreatorPos)
			{
				_spawnedAtCreatorPos = true;
				Position = Root.Entry.DebugSpawnPos.Value;
			}
			if (!_spawnedAtCreatorRot)
			{
				_spawnedAtCreatorRot = true;
				Rotation = new(
					0,
					Root.Entry.DebugSpawnRot.Value,
					0
				);
				while (Root.Environment.CurrentCamera == null) await Task.Delay(100);
				Root.Environment.CurrentCamera.Rotation = Root.Environment.CurrentCamera.Rotation with { Y = 180 + Root.Entry.DebugSpawnRot.Value };
			}
		}
#endif
		SendNetTransformReliable();
	}

	[ScriptMethod]
	public void Kick(string reason)
	{
		reason = FilterService.Filter(reason);
		if (Root.Network.IsServer)
		{
			// Kick by server
			Root.Network.DisconnectPeer((int)PeerID, reason, NetworkService.DisconnectionCodeEnum.Kicked);
		}
		else if (Root.Network.LocalPeerID == PeerID)
		{
			// Kick themselves
			Root.Network.DisconnectSelf(reason, NetworkService.DisconnectionCodeEnum.Kicked);
		}
	}

	[ScriptMethod, Attributes.Obsolete("Use PurchasesService.OwnsItem instead")]
	public void OwnsItem(int assetId, GSBCallback callback)
	{
		Root.Purchases.OwnsItemAsync(this, assetId).ContinueWith(tsk =>
		{
			if (tsk.IsCompletedSuccessfully)
			{
				bool owns = tsk.Result;
				callback.Invoke(false, owns);
			}
			else
			{
				callback.Invoke(true, false);
			}
		});
	}

	[ScriptMethod]
	public void UnequipTool()
	{
		if (HoldingTool == null) return;
		Rpc(nameof(NetUnequipTool), HoldingTool.NetworkedObjectID);
	}

	[NetRpc(AuthorityMode.Authority, CallLocal = true, TransferMode = TransferMode.Reliable)]
	private async void NetUnequipTool(string networkID)
	{
		NetworkedObject? netObj = await Root.WaitForNetObjectAsync(networkID);

		if (netObj == null) { return; }

		Tool tool = (Tool)netObj;

		Character?.SetBlendValue(CharacterModel.CharacterModelBlendEnum.ToolHoldRight, 0);
		tool.Parent = Inventory;
		HoldingTool = null;
		tool.InvokeUnequipped();
		InternalDetachTool();

		// Stop Fish Overhand Idle when tool is unequipped
		if (Character is GoScriptBuildModel gsb)
			gsb.SetHoldingTool(false);
	}

	[ScriptMethod]
	public new void Respawn()
	{
		InternalSpawn();
	}

	private async void InternalSpawn()
	{
		// Clear & Re-copy inventory
		CopyInventory();

		// Apply playerdefaults
		MaxHealth = Root.PlayerDefaults.MaxHealth;
		WalkSpeed = Root.PlayerDefaults.WalkSpeed;
		SprintSpeed = Root.PlayerDefaults.SprintSpeed;
		UseStamina = Root.PlayerDefaults.UseStamina;
		Stamina = Root.PlayerDefaults.Stamina;
		MaxStamina = Root.PlayerDefaults.MaxStamina;
		StaminaRegen = Root.PlayerDefaults.StaminaRegen;
		StaminaBurn = Root.PlayerDefaults.StaminaBurn;
		JumpPower = Root.PlayerDefaults.JumpPower;
		RespawnTime = Root.PlayerDefaults.RespawnTime;
		KeepInventory = Root.PlayerDefaults.KeepInventory;
		UseHeadTurning = Root.PlayerDefaults.UseHeadTurning;
		UseBubbleChat = Root.PlayerDefaults.UseBubbleChat;
		AutoLoadAppearance = Root.PlayerDefaults.AutoLoadAppearance;
		MovementMode = Root.PlayerDefaults.MovementMode;
		ApplyWaterDefaults(); // swimming and air (proprietary)
		CanCrouch = Root.PlayerDefaults.CanCrouch; // GSB
		if (IsLocal) Stance = Enums.PlayerStanceEnum.Stand;

		if (Character is GoScriptBuildModel ptmodel)
		{
			ptmodel.StopRagdoll();
			ptmodel.StopDeathAnimation();
		}
		Velocity = Vector3.Zero;

		ResetAppearance();
		// Wait for the warp to finish before the body can move. The old code unanchored
		// the player while WarpToSpawnPoint() was still running, so a slow spawn fell
		// through the floor instead of standing on the spawn part.
		await WarpToSpawnPoint();
		if (IsDeleted) return;

		Health = MaxHealth;
		Anchored = false;

		Rpc(nameof(NetRespawned));
	}

	private void CopyInventory()
	{
		// Only allow this operation in server
		if (!Root.Network.IsServer) return;

		if (!KeepInventory)
		{
			foreach (Instance item in Inventory.GetChildren())
			{
				item.Delete();
			}
		}

		if (Root.PlayerDefaults.Inventory != null)
		{
			foreach (Instance item in Root.PlayerDefaults.Inventory.GetChildren())
			{
				if (Inventory.FindChild(item.Name) != null || HoldingTool?.Name == item.Name) continue;

				NetworkedObject a = item.Clone();
				if (a is Instance i)
				{
					i.Parent = Inventory;
				}
			}
		}
	}

	[NetRpc(AuthorityMode.Authority, CallLocal = true, TransferMode = TransferMode.Reliable)]
	private void NetRespawned()
	{
		LastVelocity = CharacterVelocity = CharBody3D.Velocity = Vector3.Zero;
		if (Character is GoScriptBuildModel model) model.StopDeathAnimation();
		OverrideCanCollide = false;
		UpdateCollision();
		// Alive only now: the warp is done and the body stands on the spawn point, so
		// the player never gets up while the respawn is still loading.
		IsDead = false;
		Respawned?.Invoke();
	}

	[ScriptMethod]
	public void ResetAppearance()
	{
		if (WearFittingLook()) return; // a look from Characters (proprietary)
		// A solo preview can request public cosmetics without assuming another identity.
		if (Root.Entry != null && Root.Entry.IsSoloTest)
		{
			if (Globals.ReadCmdArgs().TryGetValue("avatar-id", out var id) && int.TryParse(id, out int uid) && uid > 0)
				LoadAppearance(uid);
			else LoadGuestAppearance();
			return;
		}
		// LAN runs too: a guest has no website account, so the fallback look
		// (default guest shirt, pants and face) is loaded from the built-in textures.
		if (AutoLoadAppearance) LoadAppearance(UserID);
		else ClearAppearance();
	}

	internal void AdminKick()
	{
		RpcId(1, nameof(NetAdminKick));
	}

	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable)]
	private void NetAdminKick()
	{
		var sender = Root.Players.GetPlayerFromPeerID(RemoteSenderId);

		if (sender == null) return; // Sender doesn't exist ?

		// If is creator or is admin
		if (sender.IsCreator || sender.IsAdmin)
		{
			Kick("You have been kicked by game administrator.");
		}
	}

	internal void AdminBan(string reason, long durationMinutes = 0)
	{
		RpcId(1, nameof(NetAdminBan), reason, durationMinutes);
	}

	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable)]
	private void NetAdminBan(string reason, long durationMinutes)
	{
		var sender = Root.Players.GetPlayerFromPeerID(RemoteSenderId);

		if (sender == null) return; // Sender doesn't exist ?

		// If is creator or is admin
		if (sender.IsCreator || sender.IsAdmin)
		{
			long expiry = durationMinutes > 0
				? DateTimeOffset.UtcNow.ToUnixTimeSeconds() + durationMinutes * 60
				: 0;
			Root.Players.AddBan(UserID, Name, reason, expiry);
			Kick(string.IsNullOrWhiteSpace(reason) ? "You have been banned by game administrator." : "You have been banned: " + reason);
		}
	}

	internal void AdminUnban()
	{
		RpcId(1, nameof(NetAdminUnban));
	}

	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable)]
	private void NetAdminUnban()
	{
		var sender = Root.Players.GetPlayerFromPeerID(RemoteSenderId);
		if (sender == null) return;
		if (sender.IsCreator || sender.IsAdmin)
		{
			Root.Players.RemoveBan(UserID);
		}
	}

	[ScriptEnum]
	public enum PlayerRotationModeEnum
	{
		Automatic, // Default value (works how it did before), automatically switches between rotating to movement or facing camera when Ctrl Locked or in First Person
		CameraLocked,
		Movement,
		MovementCtrlLockOnly // separate version that still locks in First Person, will only rotate to movement when Ctrl Locked
	}
}
