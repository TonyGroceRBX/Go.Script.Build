// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using GoScriptBuild.Attributes;
using GoScriptBuild.Client.Settings;
using GoScriptBuild.Client.UI;
using GoScriptBuild.Scripting;
using GoScriptBuild.Shared;
using System.Threading.Tasks;

namespace GoScriptBuild.Datamodel.Services;

[Static("CoreUI")]
public sealed partial class CoreUIService : Instance
{
	private const string CoreUIPath = "res://scenes/client/ui/core_ui.tscn";

	private int _chatBubbleRenderDistance = 40;
	private bool _useUserCard = true;
	private bool _useChat = true;
	private bool _useHealthBar = true;
	private bool _useLeaderboard = true;
	private bool _useHotBar = true;
	private bool _useBackpack = true;
	private bool _useMenuButton = true;
	private bool _useEmoteWheel = true;
	private bool _useDefaultEmotes = true;
	private bool _canRespawn = true;
	private bool _useTouchControls = true;
	private CtrlLockCursorEnum _ctrlLockCursor = CtrlLockCursorEnum.Chevron;

	public CoreUIRoot CoreUI = null!;

	public GSBSignal CtrlLockCursorChanged { get; private set; } = new();

	[ScriptProperty]
	public static float TopInset => 80;

	[Editable, ScriptProperty]
	public CtrlLockCursorEnum CtrlLockCursor
	{
		get => _ctrlLockCursor;
		set
		{
			_ctrlLockCursor = value;
			RefreshCoreUIsVisibility();
			OnPropertyChanged();
			CtrlLockCursorChanged.Invoke();
		}
	}

	[Editable, ScriptProperty]
	public int ChatBubbleRenderDistance
	{
		get => _chatBubbleRenderDistance;
		set { _chatBubbleRenderDistance = value; }
	}

	[Editable, ScriptProperty, ScriptLegacyProperty("UserCardEnabled")]
	public bool UseUserCard
	{
		get => _useUserCard;
		set { _useUserCard = value; RefreshCoreUIsVisibility(); OnPropertyChanged(); }
	}

	[Editable, ScriptProperty, ScriptLegacyProperty("ChatEnabled")]
	public bool UseChat
	{
		get => _useChat && ClientSettingsService.Instance?.Get<bool>(ClientSettingKeys.Chat.ChatEnabled) != false;
		set { _useChat = value; RefreshCoreUIsVisibility(); OnPropertyChanged(); }
	}

	[Editable, ScriptProperty, ScriptLegacyProperty("HealthBarEnabled")]
	public bool UseHealthBar
	{
		get => _useHealthBar;
		set { _useHealthBar = value; RefreshCoreUIsVisibility(); OnPropertyChanged(); }
	}

	[Editable, ScriptProperty, ScriptLegacyProperty("LeaderboardEnabled")]
	public bool UseLeaderboard
	{
		get => _useLeaderboard;
		set { _useLeaderboard = value; RefreshCoreUIsVisibility(); OnPropertyChanged(); }
	}

	[Editable, ScriptProperty, ScriptLegacyProperty("HotbarEnabled")]
	public bool UseHotbar
	{
		get => _useHotBar;
		set { _useHotBar = value; RefreshCoreUIsVisibility(); OnPropertyChanged(); }
	}

	[Editable, ScriptProperty]
	public bool UseBackpack
	{
		get => _useBackpack;
		set { _useBackpack = value; RefreshCoreUIsVisibility(); OnPropertyChanged(); }
	}

	[Editable, ScriptProperty, ScriptLegacyProperty("MenuButtonEnabled")]
	public bool UseMenuButton
	{
		get => _useMenuButton;
		set { _useMenuButton = value; RefreshCoreUIsVisibility(); OnPropertyChanged(); }
	}

	[Editable, ScriptProperty]
	public bool UseEmoteWheel
	{
		get => _useEmoteWheel;
		set { _useEmoteWheel = value; RefreshCoreUIsVisibility(); OnPropertyChanged(); }
	}

	/// <summary>The built-in emotes on the emote wheel. Off: only the world's own Emote objects show.</summary>
	[Editable, ScriptProperty]
	public bool UseDefaultEmotes
	{
		get => _useDefaultEmotes;
		set { _useDefaultEmotes = value; OnPropertyChanged(); }
	}

	/// <summary>The walking stick, jump button and camera drag on a touch screen. Off: the world draws its own buttons.</summary>
	[Editable, ScriptProperty]
	public bool UseTouchControls
	{
		get => _useTouchControls;
		set { _useTouchControls = value; RefreshCoreUIsVisibility(); OnPropertyChanged(); }
	}

	[Editable, ScriptProperty]
	public bool CanRespawn
	{
		get => _canRespawn;
		set { _canRespawn = value; OnPropertyChanged(); }
	}

	public override void Init()
	{
		Root.Loaded.Once(OnGameLoaded);

		base.Init();
	}

	internal void RefreshCoreUIsVisibility()
	{
		Root?.PlayerGUI?.ShowTouchControls(UseTouchControls);
		if (CoreUI != null)
		{
			CoreUI.UserCard.Visible = UseUserCard;
			CoreUI.Chat.Visible = UseChat;
			CoreUI.ChatButton.Visible = UseChat;
			CoreUI.HealthBar.Visible = UseHealthBar;
			CoreUI.Leaderboard.Visible = UseLeaderboard;
			CoreUI.Inventory.Visible = UseHotbar;
			CoreUI.InventoryButton.Visible = UseBackpack;
			if (!UseBackpack)
			{
				CoreUI.Inventory.CloseBackpack();
				CoreUI.InventoryButton.SetPressedNoSignal(false);
			}
			CoreUI.MenuButton.Visible = UseMenuButton;
			CoreUI.EmoteWheel.UseEmoteWheel = UseEmoteWheel;
			CoreUI.GetNode<Godot.Control>("Control/JumpButton").Visible = UseTouchControls && Root.Input.IsTouchscreen;
		}
	}

	public override void Ready()
	{
		RefreshCoreUIsVisibility();
		base.Ready();
	}

	private void OnGameLoaded()
	{
		if (Root.Network.IsServer || Root.SessionType != World.SessionTypeEnum.Client) { return; }

		CoreUIRoot coreUI = Globals.CreateInstanceFromScene<CoreUIRoot>(CoreUIPath);
		coreUI.Root = Root;
		coreUI.Service = this;
		CoreUI = coreUI;
		GDNode.AddChild(coreUI, true, Godot.Node.InternalMode.Front);
		RefreshCoreUIsVisibility();
	}

	internal async Task<CoreUIRoot> WaitRoot()
	{
		if (CoreUI != null)
		{
			return CoreUI;
		}

		while (CoreUI == null)
		{
			await Task.Delay(100);
		}

		return CoreUI;
	}

	[ScriptEnum("CtrlLockCursor")]
	public enum CtrlLockCursorEnum
	{
		None,
		Chevron,
		Stereotypical,
		StereotypicalDot,
		Tactical,
		Dot,
		TacticalDot,
		Plus,
		X
	}
}
