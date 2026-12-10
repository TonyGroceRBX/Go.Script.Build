// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Mobile.Utils;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using System;

namespace GoScriptBuild.Mobile.UI;

public partial class ViewProfilePage : MobileViewBase
{
	[Export] private AvatarPreview _avatar = null!;
	[Export] private Label _usernameLabel = null!;
	[Export] private Label _memberSinceLabel = null!;
	[Export] private Label _descriptionLabel = null!;
	[Export] private Control _aboutCard = null!;
	[Export] private Button _logoutButton = null!;
	[Export] private Button _privacyButton = null!;
	[Export] private Button _termsButton = null!;
	[Export] private Button _deleteAccountButton = null!;

	private static readonly string PrivacyPolicyUrl = $"{BrandConfig.MainEndpoint}legal/privacy";
	private static readonly string TermsUrl = $"{BrandConfig.MainEndpoint}legal/terms";
	private static readonly string DeleteAccountUrl = $"{BrandConfig.MainEndpoint}my/settings/account";

	public override void _Ready()
	{
		_logoutButton.Pressed += OnLogoutPressed;
		_privacyButton.Visible = false;
		_termsButton.Visible = false;
		_deleteAccountButton.Visible = false;
		base._Ready();
	}

	private void OnLogoutPressed()
	{
		GoScriptBuildMobileAuthAPI.Logout();
		_usernameLabel.Text = "";
		_memberSinceLabel.Text = "";
		_descriptionLabel.Text = "";
		_aboutCard.Visible = false;
		MobileUI.Singleton.SwitchTo(MobileViewEnum.Home);
	}

	public override void _EnterTree()
	{
		GoScriptBuildMobileAuthAPI.UserAuthenticated += OnUserAuthenticated;
		base._EnterTree();
	}

	public override void _ExitTree()
	{
		GoScriptBuildMobileAuthAPI.UserAuthenticated -= OnUserAuthenticated;
		base._ExitTree();
	}

	private void OnUserAuthenticated(APIMeResponse response)
	{
		LoadProfile();
	}

	public override void ShowView(object? args)
	{
		_avatar.Wave();
		LoadProfile();
		base.ShowView(args);
	}

	private async void LoadProfile()
	{
		int userID = GoScriptBuildMobileAuthAPI.CurrentUserInfo.Id;
		if (userID == 0)
		{
			return;
		}

		_avatar.LoadUser(userID);

		try
		{
			APIUserInfo user = await GoScriptBuildAPI.GetUserFromID(userID);

			_usernameLabel.Text = user.Username;
			_memberSinceLabel.Text = "Member since " + user.RegisteredAt.ToString("MMM d, yyyy");
			_descriptionLabel.Text = user.Description;
			_aboutCard.Visible = !string.IsNullOrWhiteSpace(user.Description);
		}
		catch (Exception ex)
		{
			GSB.PrintErr(ex);
		}
	}
}
