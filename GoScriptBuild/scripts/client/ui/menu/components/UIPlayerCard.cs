using GoScriptBuild.Shared;
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Datamodel.Resources;
using GoScriptBuild.Client.Social;

namespace GoScriptBuild.Client.UI;

public partial class UIPlayerCard : Node
{
	[Export] private Button _reportButton = null!;
	[Export] private Button _profileButton = null!;
	[Export] private Button _muteButton = null!;

	public Player TargetPlayer = null!;

	private GSBImageAsset _plrIconAsset = null!;

	public override void _Ready()
	{
		_plrIconAsset = new();
		GetNode<Label>("Layout/Label").Text = TargetPlayer.Name;
		RefreshEmojiBadge();
		FriendEmojiService.Changed += OnFriendEmojiChanged;

		_plrIconAsset.ResourceLoaded += OnIconLoaded;
		_plrIconAsset.ImageType = ImageTypeEnum.UserAvatarHeadshot;
		_plrIconAsset.ImageID = (uint)TargetPlayer.UserID;
		_plrIconAsset.LoadResource();

		_profileButton.Pressed += OnProfile;
		_reportButton.Pressed += OnReport;
		_muteButton.Pressed += OnMute;
		_profileButton.Visible = true;
		_profileButton.Text = "Bio";
		_reportButton.Visible = false;
		TargetPlayer.MutedChanged += UpdateMuteButton;
		_muteButton.Visible = !TargetPlayer.IsLocal;
		UpdateMuteButton();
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
		Label nameLabel = GetNode<Label>("Layout/Label");
		Node? parent = nameLabel.GetParent();
		if (parent == null) return;
		TextureRect? badge = FriendEmojiService.CreateBadge(TargetPlayer.UserID, 28);
		if (badge == null) return;
		parent.AddChild(badge);
		parent.MoveChild(badge, nameLabel.GetIndex());
		_emojiBadge = badge;
	}

	private void OnMute()
	{
		TargetPlayer.IsMuted = !TargetPlayer.IsMuted;
	}

	private void UpdateMuteButton()
	{
		_muteButton.Text = TargetPlayer.IsMuted ? "Unmute" : "Mute";
	}

	private void OnReport()
	{
	}

	private void OnProfile()
	{
		if (TargetPlayer.IsLocal)
		{
			World? world = World.Current;
			if (world == null) return;
			AcceptDialog dialog = new()
			{
				Title = "Set Your Bio",
				OkButtonText = "Save"
			};
			LineEdit edit = new()
			{
				Text = TargetPlayer.Bio,
				CustomMinimumSize = new Vector2(260, 0),
				PlaceholderText = "Short bio"
			};
			dialog.AddChild(edit);
			dialog.Confirmed += () =>
			{
				TargetPlayer.Bio = edit.Text;
				world.Network.SetMyBio(edit.Text);
			};
			AddChild(dialog);
			edit.GrabFocus();
			dialog.PopupCentered();
			return;
		}
		string bio = TargetPlayer.Bio;
		if (string.IsNullOrWhiteSpace(bio)) bio = "(no bio)";
		AcceptDialog viewDialog = new()
		{
			Title = TargetPlayer.Name + "'s Bio",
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
	}

	public override void _ExitTree()
	{
		_plrIconAsset.ResourceLoaded -= OnIconLoaded;
		_profileButton.Pressed -= OnProfile;
		_reportButton.Pressed -= OnReport;
		_muteButton.Pressed -= OnMute;
		TargetPlayer.MutedChanged -= UpdateMuteButton;
		FriendEmojiService.Changed -= OnFriendEmojiChanged;
		base._ExitTree();
	}

	private void OnIconLoaded(Resource resource)
	{
		GetNode<TextureRect>("Layout/Icon").Texture = (Texture2D)resource;
	}
}
