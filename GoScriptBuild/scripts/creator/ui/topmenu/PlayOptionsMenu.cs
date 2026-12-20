// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Creator.UI.Admin;
using GoScriptBuild.Datamodel.Creator;
using GoScriptBuild.Networking;
using System.Collections.Generic;

namespace GoScriptBuild.Creator.UI.Menus;

public partial class PlayOptionsMenu : Control
{
	[Export] private Button _playBtn = null!;
	[Export] private Button _playAtCamBtn = null!;
	[Export] private Button _stopBtn = null!;
	[Export] private OptionButton _playerCountOption = null!;
	private Button _hostLanBtn = null!;
	private Button _joinLanBtn = null!;
	private Button _adminBtn = null!;
	private SpinBox _maxPlayersInput = null!;
	private CreatorAdminPanel _adminPanel = null!;

	private ConfirmationDialog _joinDialog = null!;
	private LineEdit _addressInput = null!;
	private SpinBox _portInput = null!;

	public override void _Ready()
	{
		_playBtn.Pressed += OnPlayButtonPressed;
		GoScriptBuild.Look.GsbLook.PrimaryIcon(_playBtn); // the orange main action; the local theme hides the theme's own
		_playAtCamBtn.Pressed += OnPlayAtCamPressed;
		_stopBtn.Pressed += OnStopButtonPressed;
		CreateLanButtons();
		_hostLanBtn.Pressed += OnHostLanPressed;
		_joinLanBtn.Pressed += OnJoinLanPressed;
		_stopBtn.Disabled = true;
		CreateJoinDialog();

		_playerCountOption.ItemSelected += OnPlayerCountSelected;
		_playerCountOption.Select(0);
		_playerCountOption.Text = _playerCountOption.GetItemId(0).ToString();

		_maxPlayersInput = new SpinBox
		{
			MinValue = 1,
			MaxValue = 10000,
			Value = CreatorService.Singleton.LanHostMaxPlayers,
			Step = 1,
			TooltipText = "Maximum concurrent players allowed on the hosted server"
		};
		_maxPlayersInput.ValueChanged += OnMaxPlayersChanged;
		GetNode<HBoxContainer>("Layout").AddChild(_maxPlayersInput);

		_adminPanel = new();
		AddChild(_adminPanel);
		_adminBtn = new Button
		{
			Text = "Admin",
			CustomMinimumSize = new Vector2(70, 0),
			TooltipText = "Manage players on the hosted server (kick/ban)"
		};
		_adminBtn.Pressed += () => _adminPanel.Open();
		GetNode<HBoxContainer>("Layout").AddChild(_adminBtn);

		CreatorService.Singleton.LocalTestStarted.Connect(OnLocalTestStarted);
		CreatorService.Singleton.LocalTestStopped.Connect(OnLocalTestStopped);
	}

	private void OnPlayerCountSelected(long index)
	{
		CreatorService.Singleton.LocalTestPlayerCount = (int)_playerCountOption.GetItemId((int)index);
		_playerCountOption.Text = _playerCountOption.GetItemId((int)index).ToString();
	}

	private void OnMaxPlayersChanged(double value)
	{
		CreatorService.Singleton.LanHostMaxPlayers = (int)value;
	}

	private void OnLocalTestStarted()
	{
		_playBtn.Disabled = true;
		_playAtCamBtn.Disabled = true;
		_hostLanBtn.Disabled = true;
		// Joining is a separate process, so it stays available while a server or test runs.
		// (Before, you had to open a second Creator to join your own dedicated server.)
		_stopBtn.Disabled = false;
	}

	private void OnLocalTestStopped()
	{
		_playBtn.Disabled = false;
		_playAtCamBtn.Disabled = false;
		_hostLanBtn.Disabled = false;
		_stopBtn.Disabled = true;
	}

	private void OnPlayButtonPressed()
	{
		CreatorService.Singleton.StartLocalTest();
	}

	private void OnPlayAtCamPressed()
	{
		CreatorService.Singleton.StartLocalTest(true);
	}

	private void OnStopButtonPressed()
	{
		CreatorService.Singleton.StopLocalTest();
	}

	private void OnHostLanPressed()
	{
		CreatorService.Singleton.StartLocalLanHost();
		_adminPanel.Open();

		string[] addresses = LanServerDiscoveryHost.GetLocalIPv4Addresses();
		string addressText = addresses.Length > 0 ? string.Join(", ", addresses) : "127.0.0.1";
		string copyAddress = addresses.Length > 0 ? addresses[0] : "127.0.0.1";
		ConfirmationDialog info = new()
		{
			Title = "LAN Server Starting",
			DialogText = $"Share one of these addresses with players on your network:\n{addressText}\nUDP port {CreatorService.LanHostPort}"
		};
		info.GetOkButton().Text = "Copy Address";
		info.Confirmed += () => DisplayServer.ClipboardSet($"{copyAddress}:{CreatorService.LanHostPort}");
		AddChild(info);
		info.PopupCentered();
	}

	private void OnJoinLanPressed()
	{
		_joinDialog.PopupCentered();
		_addressInput.GrabFocus();
	}

	private void CreateJoinDialog()
	{
		_joinDialog = new() { Title = "Join LAN Server", Size = new Vector2I(380, 190) };
		VBoxContainer fields = new();
		fields.AddChild(new Label { Text = "Server address" });
		_addressInput = new LineEdit { Text = "127.0.0.1", PlaceholderText = "IP address or host name" };
		fields.AddChild(_addressInput);
		fields.AddChild(new Label { Text = "UDP port" });
		_portInput = new SpinBox { MinValue = 1, MaxValue = 65535, Value = CreatorService.LanHostPort, Step = 1 };
		fields.AddChild(_portInput);
		_joinDialog.AddChild(fields);
		_joinDialog.Confirmed += () => CreatorService.Singleton.JoinLanServer(_addressInput.Text, (int)_portInput.Value);
		AddChild(_joinDialog);
	}

	private void CreateLanButtons()
	{
		HBoxContainer layout = GetNode<HBoxContainer>("Layout");
		_hostLanBtn = new Button
		{
			Text = "Host LAN",
			CustomMinimumSize = new Vector2(82, 0),
			TooltipText = "Host this world on your local network"
		};
		_joinLanBtn = new Button
		{
			Text = "Join IP",
			CustomMinimumSize = new Vector2(72, 0),
			TooltipText = "Join a server by IP address"
		};
		layout.AddChild(_hostLanBtn);
		layout.AddChild(_joinLanBtn);
	}
}
