// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Client.Social;
using GoScriptBuild.Networking;
using System.Collections.Generic;

namespace GoScriptBuild.Client.UI.Playerlist;

public partial class UILeaderboardUserItem : Button
{
	private readonly Dictionary<Stat, Label> _statToLabel = [];

	[Export] private Label _usernameLabel = null!;
	[Export] private Control _statsBox = null!;
	[Export] private TextureRect _badgeRect = null!;
	[Export] private TextureRect _micIcon = null!;

	private Texture2D _mic0 = null!;
	private Texture2D _mic1 = null!;
	private Texture2D _mic2 = null!;
	private Texture2D _mic3 = null!;

	public Player TargetPlayer = null!;
	public UILeaderboard Leaderboard = null!;

	public override void _Ready()
	{
		_usernameLabel.Text = TargetPlayer.Name;
		RefreshEmojiBadge();

		if (TargetPlayer.UserInfo.HasValue)
		{
			UpdateUserInfo(TargetPlayer.UserInfo.Value);
		}
		else
		{
			TargetPlayer.UserInfoReady += UpdateUserInfo;
		}

		TargetPlayer.StatChanged.Connect(OnStatChanged);
		FriendEmojiService.Changed += OnFriendEmojiChanged;

		UpdateBadge();
		UpdateMicIcon();

		_mic0 = GD.Load<Texture2D>("res://assets/textures/client/ui/playerlist/mic_0.png");
		_mic1 = GD.Load<Texture2D>("res://assets/textures/client/ui/playerlist/mic_1.png");
		_mic2 = GD.Load<Texture2D>("res://assets/textures/client/ui/playerlist/mic_2.png");
		_mic3 = GD.Load<Texture2D>("res://assets/textures/client/ui/playerlist/mic_3.png");
	}

	public override void _Process(double delta)
	{
		base._Process(delta);
		UpdateMicIcon();
	}

	private void OnStatChanged(Stat s, object? _)
	{
		UpdateStat(s);
	}

	public override void _ExitTree()
	{
		TargetPlayer.UserInfoReady -= UpdateUserInfo;
		TargetPlayer.StatChanged.Disconnect(OnStatChanged);
		FriendEmojiService.Changed -= OnFriendEmojiChanged;
		base._ExitTree();
	}

	public void AddStat(Stat stat)
	{
		Label l = new()
		{
			CustomMinimumSize = new(70, 0),
			HorizontalAlignment = HorizontalAlignment.Center,
			TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
		};
		_statsBox.AddChild(l);
		_statToLabel[stat] = l;
		UpdateStat(stat);
	}

	public void UpdateStat(Stat stat)
	{
		if (!_statToLabel.TryGetValue(stat, out Label? label)) return;
		label.Text = stat.GetDisplayValue(TargetPlayer);

		Leaderboard.QueueSortList();
	}

	private void UpdateUserInfo(APIUserInfo info)
	{
		TargetPlayer.UserInfoReady -= UpdateUserInfo;
		UpdateBadge();
	}

	private void UpdateBadge()
	{
		string badgePath = Player.GetBadgeIconPath(TargetPlayer);
		if (badgePath.Length > 0)
			_badgeRect.Texture = GD.Load<Texture2D>(badgePath);
	}

	private void UpdateMicIcon()
	{
		if (_micIcon == null) return;

		var mgr = GetNodeOrNull<EOSNetworkManager>("/root/EOSNetworkManager");
		if (mgr == null)
		{
			_micIcon.Visible = false;
			return;
		}

		// Determine if this player has a mic enabled
		bool playerHasMicEnabled;
		if (TargetPlayer.Name == mgr.LocalPlayerName)
		{
			// Local player: check mic muted/enabled state
			playerHasMicEnabled = mgr.HasMicEnabled && !mgr.IsMicMuted;
		}
		else
		{
			// Remote player: check if they have voice enabled / active voice state
			playerHasMicEnabled = mgr.GetPlayerVoiceLevel(TargetPlayer.Name) > 0 || mgr.VoiceEnabled;
		}

		if (!playerHasMicEnabled)
		{
			_micIcon.Visible = false;
			return;
		}

		_micIcon.Visible = true;
		int level = mgr.GetPlayerVoiceLevel(TargetPlayer.Name);
		switch (level)
		{
			case 1: _micIcon.Texture = _mic1; break;
			case 2: _micIcon.Texture = _mic2; break;
			case 3: _micIcon.Texture = _mic3; break;
			default: _micIcon.Texture = _mic0; break;
		}
	}

	private TextureRect? _emojiBadge;

	private void OnFriendEmojiChanged(int userID)
	{
		if (userID == TargetPlayer.UserID) RefreshEmojiBadge();
	}

	private void RefreshEmojiBadge()
	{
		if (_emojiBadge != null)
		{
			_emojiBadge.QueueFree();
			_emojiBadge = null;
		}
		Node? parent = _usernameLabel.GetParent();
		if (parent == null) return;
		TextureRect? badge = FriendEmojiService.CreateBadge(TargetPlayer.UserID, 16);
		if (badge == null) return;
		parent.AddChild(badge);
		parent.MoveChild(badge, _usernameLabel.GetIndex());
		_emojiBadge = badge;
	}

	public override void _Pressed()
	{
		Leaderboard.UserOptions.PopupAt(this);
		base._Pressed();
	}
}
