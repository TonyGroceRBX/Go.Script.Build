using GoScriptBuild.Shared;
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Client.Social;
using GoScriptBuild.Client.UI.Chat;

namespace GoScriptBuild.Client.UI.Playerlist;

public partial class UILeaderboardUserOptions : Control
{
	[Export] private AnimationPlayer _animPlay = null!;
	[Export] private Control _optionsLayout = null!;
	[Export] private Button _addFriendBtn = null!;
	[Export] private Button _removeFriendBtn = null!;
	[Export] private Button _viewProfileBtn = null!;
	[Export] private Button _muteBtn = null!;
	[Export] private Control _loaderView = null!;
	private Button _emojiBtn = null!;
	public bool Active { get; private set; } = false;
	public UILeaderboardUserItem? Target;
	private World _root = null!;
	private int _lastReq = 0;

	public override void _Ready()
	{
		Visible = false;
		_viewProfileBtn.Pressed += OnViewProfile;
		_viewProfileBtn.Visible = true;
		_viewProfileBtn.Text = "Bio";
		_emojiBtn = new Button { Text = "Set Emoji" };
		_optionsLayout.AddChild(_emojiBtn);
		_emojiBtn.Pressed += OnSetEmoji;
		_addFriendBtn.Pressed += OnAddFriend;
		_removeFriendBtn.Pressed += OnRemoveFriend;
		_muteBtn.Pressed += OnMute;
		base._Ready();
	}

	private void OnMute()
	{
		if (Target == null) return;
		Target.TargetPlayer.IsMuted = !Target.TargetPlayer.IsMuted;
		Disappear();
	}

	private void OnAddFriend()
	{
		if (Target == null) return;
		Player plr = Target.TargetPlayer;
		if (ClientFriendService.HasPendingFrom(plr.UserID))
		{
			_root.Network.AcceptFriendRequest(plr.UserID);
		}
		else
		{
			_root.Network.SendFriendRequest(plr.UserID);
		}
		Disappear();
	}

	private void OnRemoveFriend()
	{
		if (Target == null) return;
		Player plr = Target.TargetPlayer;
		if (ClientFriendService.HasPendingFrom(plr.UserID))
		{
			_root.Network.DeclineFriendRequest(plr.UserID);
		}
		else
		{
			_root.Network.RemoveFriend(plr.UserID);
		}
		Disappear();
	}

	private void OnViewProfile()
	{
		if (Target == null) return;
		Player plr = Target.TargetPlayer;
		if (plr.IsLocal)
		{
			AcceptDialog editDialog = new()
			{
				Title = "Set Your Bio",
				OkButtonText = "Save"
			};
			LineEdit edit = new()
			{
				Text = plr.Bio,
				CustomMinimumSize = new Vector2(220, 0),
				PlaceholderText = "Short bio"
			};
			editDialog.AddChild(edit);
			editDialog.Confirmed += () =>
			{
				plr.Bio = edit.Text;
				_root.Network.SetMyBio(edit.Text);
			};
			AddChild(editDialog);
			edit.GrabFocus();
			editDialog.PopupCentered();
			Disappear();
			return;
		}
		string bio = plr.Bio;
		if (string.IsNullOrWhiteSpace(bio)) bio = "(no bio)";
		AcceptDialog viewDialog = new()
		{
			Title = plr.Name + "'s Bio",
			OkButtonText = "Close"
		};
		Label label = new()
		{
			Text = bio,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			CustomMinimumSize = new Vector2(320, 0)
		};
		ScrollContainer scroll = new() { CustomMinimumSize = new Vector2(340, 160) };
		scroll.AddChild(label);
		viewDialog.AddChild(scroll);
		AddChild(viewDialog);
		viewDialog.PopupCentered();
		Disappear();
	}

	private void OnSetEmoji()
	{
		if (Target == null) return;
		Player plr = Target.TargetPlayer;
		AcceptDialog dialog = new()
		{
			Title = "Set Emoji for " + plr.Name,
			OkButtonText = "Done"
		};
		UIEmojiPicker picker = GD.Load<PackedScene>("res://scenes/client/ui/chat/emoji_picker.tscn").Instantiate<UIEmojiPicker>();
		dialog.AddChild(picker);
		picker.Initialize();
		picker.ShowFullPicker(340);
		picker.EmojiPicked += (emojiName) =>
		{
			FriendEmojiService.Set(plr.UserID, emojiName);
		};
		AddChild(dialog);
		picker.Visible = true;
		dialog.PopupCentered();
		Disappear();
	}

	private void ShowLoader(bool show)
	{
		_loaderView.Visible = show;
		_optionsLayout.Visible = !show;
	}

	public async void PopupAt(UILeaderboardUserItem item)
	{
		if (Active) return;
		_lastReq++;
		Active = true;
		Target = item;
		_root = Target.Leaderboard.CoreUI.Root;

		_muteBtn.Visible = !item.TargetPlayer.IsLocal;
		_muteBtn.Text = item.TargetPlayer.IsMuted ? "Unmute" : "Mute";

		Player target = item.TargetPlayer;
		bool pending = ClientFriendService.HasPendingFrom(target.UserID);
		bool friends = ClientFriendService.IsFriend(target.UserID);
		_addFriendBtn.Visible = !target.IsLocal && (pending || !friends);
		_addFriendBtn.Text = pending ? "Accept Friend" : "Add Friend";
		_removeFriendBtn.Visible = !target.IsLocal && (pending || friends);
		_removeFriendBtn.Text = pending ? "Decline" : "Remove Friend";

		GlobalPosition = item.GetNode<Control>("InfoSpawn").GlobalPosition;
		_animPlay.Stop();
		_animPlay.Play("appear");

		// TODO: Do add/remove friend options
		/*
		int myReq = _lastReq;
		
		ShowLoader(true);

		// Fetch friendship status
		bool isFriends = await _root.Social.WebCheckAreFriends(_root.Players.LocalPlayer.UserID, item.TargetPlayer.UserID);

		// If another option opened
		if (myReq != _lastReq) return;
		_addFriendBtn.Visible = !isFriends;
		_removeFriendBtn.Visible = isFriends;
		ShowLoader(false);
		*/
	}

	public void Disappear()
	{
		if (!Active) return;
		Active = false;
		Target = null;
		_animPlay.Stop();
		_animPlay.Play("disappear");
	}

	public override void _Input(InputEvent @event)
	{
		if (@event is InputEventMouseButton btn && btn.IsReleased())
		{
			if (!_optionsLayout.GetGlobalRect().HasPoint(btn.GlobalPosition))
			{
				if (Target != null && Target.GetGlobalRect().HasPoint(btn.GlobalPosition))
				{
					return; // Click was on the target item, ignore
				}

				Disappear();
			}
		}
		base._Input(@event);
	}
}
