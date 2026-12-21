// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Creator.UI.Wizards;
using GoScriptBuild.Datamodel.Creator;
using GoScriptBuild.Networking;
using GoScriptBuild.Creator.Settings;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GoScriptBuild.Creator.UI.Splashes;

public partial class StartupSplash : Control
{
	private const string BannersLocation = "res://assets/textures/creator/banner/";

	[Export] private Button _newButton = null!;
	[Export] private Button _openButton = null!;
	[Export] private Button _recentsButton = null!;
	[Export] private Button _closeButton = null!;
	[Export] private Label _versionNumber = null!;
	[Export] private TextureRect _banner = null!;
	private ConfirmationDialog _serverBrowser = null!;
	private ItemList _serverList = null!;
	private Button _refreshServersButton = null!;
	private Button _addServerButton = null!;
	private Button _removeServerButton = null!;
	private bool _internetMode;
	private bool _savedMode;
	private IReadOnlyList<LanServerInfo> _servers = [];
	private int _selectedServer = -1;
	private readonly Dictionary<SavedServer, bool> _savedOnline = [];

	public static StartupSplash Singleton { get; private set; } = null!;

	public StartupSplash()
	{
		Singleton = this;
	}

	public override void _Ready()
	{
		_newButton.Pressed += OnNew;
		GoScriptBuild.Look.GsbLook.PrimaryInPlace(_newButton);
		_openButton.Pressed += CreatorService.Interface.PromptOpenWorld;
		_closeButton.Pressed += Close;
		LanServerDiscoveryHost.ConfigurePublicDirectoryEndpoint(CreatorSettingsService.Instance.Get<string>(CreatorSettingKeys.Network.ServerDirectoryUrl));
		AddLanActions();
		CreateServerBrowser();
		_versionNumber.Text = Globals.AppVersion;

		string randomized = ArrayUtils.GetRandom(ResourceLoader.ListDirectory(BannersLocation));
		string pathTo = BannersLocation.PathJoin(randomized);
		_banner.Texture = GD.Load<Texture2D>(pathTo);
		base._Ready();
	}

	private void OnNew()
	{
		NewProjectWizard.Singleton.ReturnToSplash = true;
		NewProjectWizard.Singleton.Open();
		Close();
	}

	private void AddLanActions()
	{
		VBoxContainer actions = (VBoxContainer)_newButton.GetParent();
		Button join = new() { Text = "Join LAN Server", Alignment = HorizontalAlignment.Left, CustomMinimumSize = new(0, 38) };
		Button host = new() { Text = "Host Dedicated Server", Alignment = HorizontalAlignment.Left, CustomMinimumSize = new(0, 38) };
		join.Pressed += OpenServerBrowser;
		host.Pressed += () => GoScriptBuild.Hosting.HostServerDialog.Open(this); // GSB: own server window, website listing, keeps running
		HBoxContainer maxPlayersRow = new();
		maxPlayersRow.AddChild(new Label { Text = "Max players", CustomMinimumSize = new(90, 0) });
		SpinBox maxPlayers = new()
		{
			MinValue = 1,
			MaxValue = 10000,
			Value = CreatorService.Singleton.LanHostMaxPlayers,
			Step = 1,
			TooltipText = "Maximum concurrent players allowed on the hosted server",
			CustomMinimumSize = new(120, 0)
		};
		maxPlayers.ValueChanged += value => CreatorService.Singleton.LanHostMaxPlayers = (int)value;
		maxPlayersRow.AddChild(maxPlayers);
		HBoxContainer nameRow = new();
		nameRow.AddChild(new Label { Text = "Server name", CustomMinimumSize = new(90, 0) });
		LineEdit nameInput = new()
		{
			Text = CreatorService.Singleton.LanHostName,
			CustomMinimumSize = new(240, 0),
			PlaceholderText = "My Server"
		};
		nameInput.TextChanged += value => CreatorService.Singleton.LanHostName = value;
		nameRow.AddChild(nameInput);
		HBoxContainer genreRow = new();
		genreRow.AddChild(new Label { Text = "Genre", CustomMinimumSize = new(90, 0) });
		LineEdit genreInput = new()
		{
			Text = CreatorService.Singleton.LanHostGenre,
			CustomMinimumSize = new(160, 0),
			PlaceholderText = GoScriptBuild.Worlds.WorldGenres.Default
		};
		genreInput.TextChanged += value => CreatorService.Singleton.LanHostGenre = value;
		genreRow.AddChild(genreInput);
		OptionButton genrePresets = new() { CustomMinimumSize = new(140, 0) };
		foreach (string preset in GoScriptBuild.Worlds.WorldGenres.All) // GSB: the website's genres
		{
			genrePresets.AddItem(preset);
		}
		genrePresets.AddItem("Custom...");
		genrePresets.ItemSelected += index =>
		{
			string chosen = genrePresets.GetItemText((int)index);
			if (chosen == "Custom...")
			{
				genreInput.GrabFocus();
				genreInput.SelectAll();
			}
			else
			{
				genreInput.Text = chosen;
			}
			genrePresets.Selected = -1;
		};
		genreRow.AddChild(genrePresets);
		actions.AddChild(join);
		actions.AddChild(host);
		actions.AddChild(maxPlayersRow);
		actions.AddChild(nameRow);
		actions.AddChild(genreRow);
		actions.MoveChild(join, _openButton.GetIndex() + 1);
		actions.MoveChild(host, join.GetIndex() + 1);
		actions.MoveChild(maxPlayersRow, host.GetIndex() + 1);
		actions.MoveChild(nameRow, maxPlayersRow.GetIndex() + 1);
		actions.MoveChild(genreRow, nameRow.GetIndex() + 1);
	}

	private void CreateServerBrowser()
	{
		_serverBrowser = new() { Title = "Server Browser", MinSize = new Vector2I(520, 420) };
		VBoxContainer content = new();
		HBoxContainer modes = new();
		Button lanButton = new() { Text = "LAN" };
		Button internetButton = new() { Text = "Internet" };
		Button savedButton = new() { Text = "Saved" };
		lanButton.Pressed += () => _ = RefreshServers(false, false);
		internetButton.Pressed += () => _ = RefreshServers(true, false);
		savedButton.Pressed += () => _ = RefreshServers(false, true);
		modes.AddChild(lanButton);
		modes.AddChild(internetButton);
		modes.AddChild(savedButton);
		content.AddChild(modes);
		HBoxContainer actionRow = new();
		_refreshServersButton = new Button { Text = "Refresh" };
		_refreshServersButton.Pressed += () => _ = RefreshServers(_internetMode, _savedMode);
		_addServerButton = new Button { Text = "Add Saved" };
		_addServerButton.Pressed += OnAddSavedServer;
		_removeServerButton = new Button { Text = "Remove Saved" };
		_removeServerButton.Pressed += OnRemoveSavedServer;
		actionRow.AddChild(_refreshServersButton);
		actionRow.AddChild(_addServerButton);
		actionRow.AddChild(_removeServerButton);
		content.AddChild(actionRow);
		_serverList = new ItemList { CustomMinimumSize = new Vector2(480, 300), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		_serverList.ItemSelected += index => _selectedServer = (int)index;
		_serverList.ItemActivated += index =>
		{
			_selectedServer = (int)index;
			JoinSelectedServer();
		};
		content.AddChild(_serverList);
		_serverBrowser.AddChild(content);
		_serverBrowser.GetOkButton().Text = "Join";
		_serverBrowser.Confirmed += JoinSelectedServer;
		AddChild(_serverBrowser);
	}

	private void OpenServerBrowser()
	{
		_serverBrowser.PopupCentered();
		_ = RefreshServers(false, false);
	}

	private async Task RefreshServers(bool internetMode, bool savedMode)
	{
		_internetMode = internetMode;
		_savedMode = savedMode;
		LanServerDiscoveryHost.ConfigurePublicDirectoryEndpoint(CreatorSettingsService.Instance.Get<string>(CreatorSettingKeys.Network.ServerDirectoryUrl));
		_serverBrowser.Title = savedMode ? "Saved Servers" : internetMode ? "Internet Server Browser" : "LAN Server Browser";
		_addServerButton.Visible = savedMode;
		_removeServerButton.Visible = savedMode;
		_refreshServersButton.Disabled = true;
		_serverList.Clear();
		_selectedServer = -1;

		if (savedMode)
		{
			await RefreshSavedServers();
			_refreshServersButton.Disabled = false;
			return;
		}

		if (internetMode)
		{
			_serverList.AddItem("Loading Internet servers. A sleeping free directory may take up to a minute to wake.");
		}
		try
		{
			if (internetMode && LanServerDiscoveryHost.PublicDirectoryEndpoint == null)
			{
				_serverList.AddItem("Set the directory URL in Settings > Network to use the Internet browser.");
				return;
			}
			_servers = internetMode
				? await LanServerDiscoveryHost.DiscoverPublicAsync()
				: await LanServerDiscoveryHost.DiscoverAsync();
			_serverList.Clear();
			foreach (LanServerInfo server in _servers)
			{
				string occupancy = server.MaxPlayers > 0 ? $"    {server.Players}/{server.MaxPlayers}" : "";
				string genre = string.IsNullOrWhiteSpace(server.Genre) ? "" : $"    [{server.Genre}]";
				string map = string.IsNullOrWhiteSpace(server.Map) ? "" : $"    {server.Map}";
				_serverList.AddItem($"{server.Name}    {server.Address}:{server.Port}{occupancy}{genre}{map}");
			}
			if (_servers.Count == 0)
			{
				_serverList.AddItem(internetMode ? "No Internet servers are currently listed." : "No LAN servers found. Check the host and firewall, then refresh.");
			}
		}
		catch (System.Exception ex)
		{
			_serverList.Clear();
			_serverList.AddItem($"Server scan failed: {ex.Message}");
		}
		finally
		{
			_refreshServersButton.Disabled = false;
		}
	}

	private async Task RefreshSavedServers()
	{
		IReadOnlyList<SavedServer> saved = SavedServersService.All;
		_serverList.Clear();
		if (saved.Count == 0)
		{
			_serverList.AddItem("No saved servers. Use Add Saved to remember a server.");
			return;
		}
		_serverList.AddItem("Pinging saved servers...");
		for (int i = 0; i < saved.Count; i++)
		{
			bool online = await SavedServersService.IsOnlineAsync(saved[i]);
			_savedOnline[saved[i]] = online;
		}
		_serverList.Clear();
		for (int i = 0; i < saved.Count; i++)
		{
			SavedServer s = saved[i];
			string status = _savedOnline.TryGetValue(s, out bool online) && online ? "Online" : "Offline";
			_serverList.AddItem($"{s.Name}    {s.Address}:{s.Port}    [{status}]");
		}
	}

	private void OnAddSavedServer()
	{
		ConfirmationDialog dialog = new()
		{
			Title = "Save Server",
			OkButtonText = "Save"
		};
		VBoxContainer box = new();
		LineEdit name = new() { PlaceholderText = "Name (optional)", CustomMinimumSize = new(260, 0) };
		LineEdit address = new() { PlaceholderText = "Address", CustomMinimumSize = new(260, 0) };
		SpinBox port = new() { MinValue = 1, MaxValue = 65535, Value = CreatorService.LanHostPort, Step = 1, CustomMinimumSize = new(260, 0) };
		box.AddChild(name);
		box.AddChild(address);
		box.AddChild(port);
		dialog.AddChild(box);
		dialog.Confirmed += () =>
		{
			if (string.IsNullOrWhiteSpace(address.Text)) return;
			SavedServersService.Add(name.Text, address.Text, (int)port.Value);
			_ = RefreshServers(false, true);
		};
		AddChild(dialog);
		dialog.PopupCentered();
	}

	private void OnRemoveSavedServer()
	{
		if (_selectedServer < 0 || _selectedServer >= SavedServersService.All.Count) return;
		SavedServersService.Remove(SavedServersService.All[_selectedServer]);
		_ = RefreshServers(false, true);
	}

	private void JoinSelectedServer()
	{
		if (_selectedServer < 0) return;
		if (_savedMode)
		{
			IReadOnlyList<SavedServer> saved = SavedServersService.All;
			if (_selectedServer >= saved.Count) return;
			SavedServer s = saved[_selectedServer];
			_serverBrowser.Hide();
			CreatorService.Singleton.JoinLanServer(s.Address, s.Port);
			return;
		}
		if (_selectedServer >= _servers.Count) return;
		LanServerInfo server = _servers[_selectedServer];
		_serverBrowser.Hide();
		CreatorService.Singleton.JoinLanServer(server.Address, server.Port);
	}

	private void OnHostDedicatedPressed()
	{
		CreatorService.Interface.PromptFileSelect(new()
		{
			Title = "Choose a Project to Host",
			DialogMode = DisplayServer.FileDialogMode.OpenFile,
			Filters = ["*.gsbproj;GoScriptBuild Project"]
		}, OnDedicatedProjectSelected);
	}

	private async void OnDedicatedProjectSelected(string[] paths)
	{
		if (paths.Length == 0 || string.IsNullOrWhiteSpace(paths[0])) return;
		try
		{
			await CreatorService.Singleton.CreateNewSession(paths[0]);
			CreatorService.Singleton.StartDedicatedLanHost();
			ShowDedicatedHostAddress();
		}
		catch (System.Exception ex)
		{
			CreatorService.Interface.PopupAlert(ex.Message, "Could not host server");
		}
	}

	private void ShowDedicatedHostAddress()
	{
		string[] addresses = LanServerDiscoveryHost.GetLocalIPv4Addresses();
		string hostAddress = addresses.Length > 0 ? addresses[0] : "127.0.0.1";
		ConfirmationDialog dialog = new()
		{
			Title = "Dedicated Server Starting",
			DialogText = $"Share this address with players on your network:\n{hostAddress}:{CreatorService.LanHostPort}\n\nKeep Creator open while the server is running."
		};
		dialog.GetOkButton().Text = "Copy Address";
		dialog.Confirmed += () => DisplayServer.ClipboardSet($"{hostAddress}:{CreatorService.LanHostPort}");
		AddChild(dialog);
		dialog.PopupCentered();
	}

	public void Open()
	{
		Visible = true;
	}

	public void Close()
	{
		Visible = false;
	}

}
