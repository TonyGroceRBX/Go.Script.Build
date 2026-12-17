// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// LAUNCHER-ADD: standalone join-server launcher window.

using Godot;
using GoScriptBuild.Client.WebAPI;
using GoScriptBuild.Networking;
using GoScriptBuild.Shared;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace GoScriptBuild.Client.UI;

/// <summary>
/// A small window whose only job is to browse and join servers. Joining
/// relaunches this same program as the game client with -lan-join.
/// </summary>
public partial class ServerLauncherWindow : Window
{
	private ItemList _serverList = null!;
	private Button _refreshButton = null!;
	private Label _statusLabel = null!;
	private LineEdit _quickAddress = null!;
	private SpinBox _quickPort = null!;
	private bool _internetMode;
	private bool _savedMode;
	private IReadOnlyList<LanServerInfo> _servers = [];
	private IReadOnlyList<EOSNetworkManager.LobbyInfo> _lobbies = [];
	private bool _eosReady;
	private int _selectedServer = -1;
	private readonly Dictionary<SavedServer, bool> _savedOnline = [];

	public override void _Ready()
	{
		Title = "GoScriptBuild Launcher";
		MinSize = new Vector2I(620, 520);

		VBoxContainer root = new();
		root.AddChild(new Label { Text = "GoScriptBuild", CustomMinimumSize = new(0, 30) });
		_statusLabel = new Label { Text = "Select a server to join" };
		root.AddChild(_statusLabel);

		HBoxContainer modes = new();
		Button lan = new() { Text = "LAN" };
		Button internet = new() { Text = "Internet" };
		Button saved = new() { Text = "Saved" };
		lan.Pressed += () => _ = Refresh(false, false);
		internet.Pressed += () => _ = Refresh(true, false);
		saved.Pressed += () => _ = Refresh(false, true);
		modes.AddChild(lan);
		modes.AddChild(internet);
		modes.AddChild(saved);
		root.AddChild(modes);

		HBoxContainer actions = new();
		_refreshButton = new Button { Text = "Refresh" };
		_refreshButton.Pressed += () => _ = Refresh(_internetMode, _savedMode);
		Button addSaved = new() { Text = "Add Saved" };
		addSaved.Pressed += OnAddSaved;
		Button removeSaved = new() { Text = "Remove Saved" };
		removeSaved.Pressed += OnRemoveSaved;
		Button addList = new() { Text = "Add List URL" };
		addList.Pressed += OnAddListUrl;
		Button manageLists = new() { Text = "Manage Lists" };
		manageLists.Pressed += OnManageLists;
		actions.AddChild(_refreshButton);
		actions.AddChild(addSaved);
		actions.AddChild(removeSaved);
		actions.AddChild(addList);
		actions.AddChild(manageLists);
		root.AddChild(actions);

		_serverList = new ItemList { CustomMinimumSize = new Vector2(580, 320), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		_serverList.ItemSelected += index => _selectedServer = (int)index;
		_serverList.ItemActivated += index =>
		{
			_selectedServer = (int)index;
			JoinSelected();
		};
		root.AddChild(_serverList);

		// Quick join by address (for dedicated servers shared by IP:port).
		HBoxContainer quick = new();
		quick.AddChild(new Label { Text = "Join by address", CustomMinimumSize = new(110, 0) });
		_quickAddress = new LineEdit { PlaceholderText = "IP or host", CustomMinimumSize = new(200, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		quick.AddChild(_quickAddress);
		quick.AddChild(new Label { Text = ":", CustomMinimumSize = new(10, 0) });
		_quickPort = new SpinBox { MinValue = 1, MaxValue = 65535, Value = 24221, Step = 1, CustomMinimumSize = new(90, 0) };
		quick.AddChild(_quickPort);
		Button quickJoin = new() { Text = "Join" };
		quickJoin.Pressed += QuickJoin;
		quick.AddChild(quickJoin);
		root.AddChild(quick);

		Button join = new() { Text = "Join Server", CustomMinimumSize = new(0, 40) };
		join.Pressed += JoinSelected;
		root.AddChild(join);

		AddChild(root);
	}

	private async Task Refresh(bool internetMode, bool savedMode)
	{
		_internetMode = internetMode;
		_savedMode = savedMode;
		_refreshButton.Disabled = true;
		_serverList.Clear();
		_selectedServer = -1;

		if (savedMode)
		{
			await RefreshSaved();
			_refreshButton.Disabled = false;
			return;
		}

		try
		{
			_servers = internetMode
				? await ServerListService.FetchAsync()
				: await LanServerDiscoveryHost.DiscoverAsync();
			_lobbies = internetMode ? await FetchHostedLobbies() : [];
			_serverList.Clear();
			foreach (LanServerInfo server in _servers)
			{
				string occupancy = server.MaxPlayers > 0 ? $"    {server.Players}/{server.MaxPlayers}" : "";
				string genre = string.IsNullOrWhiteSpace(server.Genre) ? "" : $"    [{server.Genre}]";
				_serverList.AddItem($"{server.Name}    {server.Address}:{server.Port}{occupancy}{genre}");
			}
			foreach (var lobby in _lobbies)
				_serverList.AddItem($"{lobby.ServerName}    GoScriptBuild Cloud    {lobby.PlayerCount}/{lobby.MaxPlayers}");
			if (_servers.Count == 0 && _lobbies.Count == 0)
			{
				_serverList.AddItem(internetMode ? "No Internet servers listed." : "No LAN servers found.");
			}
		}
		catch (System.Exception ex)
		{
			_serverList.Clear();
			_serverList.AddItem($"Scan failed: {ex.Message}");
		}
		finally
		{
			_refreshButton.Disabled = false;
		}
	}

	private async Task<IReadOnlyList<EOSNetworkManager.LobbyInfo>> FetchHostedLobbies()
	{
		var manager = GetNodeOrNull<EOSNetworkManager>("/root/EOSNetworkManager");
		if (manager == null) return [];
		if (!_eosReady)
			_eosReady = await manager.InitializeEOSAsync(false) && await manager.LoginDeviceIdAsync("Player");
		return _eosReady ? await manager.FindLobbiesAsync(50) : [];
	}

	private async Task RefreshSaved()
	{
		IReadOnlyList<SavedServer> saved = SavedServersService.All;
		_serverList.Clear();
		if (saved.Count == 0)
		{
			_serverList.AddItem("No saved servers.");
			return;
		}
		for (int i = 0; i < saved.Count; i++)
		{
			bool online = await SavedServersService.IsOnlineAsync(saved[i]);
			_savedOnline[saved[i]] = online;
		}
		for (int i = 0; i < saved.Count; i++)
		{
			SavedServer s = saved[i];
			string status = _savedOnline.TryGetValue(s, out bool online) && online ? "Online" : "Offline";
			_serverList.AddItem($"{s.Name}    {s.Address}:{s.Port}    [{status}]");
		}
	}

	private void OnAddSaved()
	{
		AcceptDialog dialog = new() { Title = "Save Server", OkButtonText = "Save" };
		VBoxContainer box = new();
		LineEdit name = new() { PlaceholderText = "Name (optional)", CustomMinimumSize = new(280, 0) };
		LineEdit address = new() { PlaceholderText = "Address", CustomMinimumSize = new(280, 0) };
		SpinBox port = new() { MinValue = 1, MaxValue = 65535, Value = 24221, Step = 1, CustomMinimumSize = new(280, 0) };
		box.AddChild(name);
		box.AddChild(address);
		box.AddChild(port);
		dialog.AddChild(box);
		dialog.Confirmed += () =>
		{
			if (string.IsNullOrWhiteSpace(address.Text)) return;
			SavedServersService.Add(name.Text, address.Text, (int)port.Value);
			_ = Refresh(false, true);
		};
		AddChild(dialog);
		dialog.PopupCentered();
	}

	private void OnAddListUrl()
	{
		AcceptDialog dialog = new() { Title = "Add Server List URL", OkButtonText = "Add" };
		VBoxContainer box = new();
		LineEdit url = new() { PlaceholderText = "https://script.google.com/macros/s/.../exec", CustomMinimumSize = new(360, 0) };
		box.AddChild(new Label { Text = "Paste an Apps Script web app URL (reads a Google Sheet). Servers from all added lists are merged.", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new(360, 0) });
		box.AddChild(url);
		dialog.AddChild(box);
		dialog.Confirmed += () =>
		{
			if (!string.IsNullOrWhiteSpace(url.Text))
				ServerListService.Add(url.Text.Trim());
			_ = Refresh(true, false);
		};
		AddChild(dialog);
		dialog.PopupCentered();
	}

	private void OnManageLists()
	{
		AcceptDialog dialog = new() { Title = "Server Lists", OkButtonText = "Done" };
		VBoxContainer box = new();
		box.AddChild(new Label { Text = "Saved list URLs. Select one and Remove to delete it.", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new(360, 0) });
		ItemList list = new() { CustomMinimumSize = new(360, 160) };
		foreach (string u in ServerListService.Urls) list.AddItem(u);
		box.AddChild(list);
		HBoxContainer row = new();
		Button remove = new() { Text = "Remove Selected" };
		remove.Pressed += () =>
		{
			int idx = (int)list.GetSelectedItems().FirstOrDefault();
			if (idx >= 0 && idx < list.ItemCount)
			{
				string[] urls = ServerListService.Urls.ToArray();
				if (idx < urls.Length) ServerListService.Remove(urls[idx]);
				list.Clear();
				foreach (string u in ServerListService.Urls) list.AddItem(u);
				_ = Refresh(true, false);
			}
		};
		Button clear = new() { Text = "Clear All" };
		clear.Pressed += () =>
		{
			ServerListService.Clear();
			list.Clear();
			_ = Refresh(true, false);
		};
		row.AddChild(remove);
		row.AddChild(clear);
		box.AddChild(row);
		dialog.AddChild(box);
		AddChild(dialog);
		dialog.PopupCentered();
	}

	private void OnRemoveSaved()
	{
		if (_selectedServer < 0 || _selectedServer >= SavedServersService.All.Count) return;
		SavedServersService.Remove(SavedServersService.All[_selectedServer]);
		_ = Refresh(false, true);
	}

	private void QuickJoin()
	{
		string address = _quickAddress.Text.Trim();
		if (string.IsNullOrWhiteSpace(address)) { _statusLabel.Text = "Enter an address."; return; }
		JoinServer(address, (int)_quickPort.Value, "");
	}

	private void JoinSelected()
	{
		if (_selectedServer < 0) return;
		if (!_savedMode && _internetMode && _selectedServer >= _servers.Count)
		{
			int index = _selectedServer-_servers.Count;
			if (index < _lobbies.Count) JoinHosted(_lobbies[index]);
			return;
		}
		string address;
		int port;
		string name;
		if (_savedMode)
		{
			IReadOnlyList<SavedServer> saved = SavedServersService.All;
			if (_selectedServer >= saved.Count) return;
			SavedServer s = saved[_selectedServer];
			address = s.Address;
			port = s.Port;
			name = s.Name;
		}
		else
		{
			if (_selectedServer >= _servers.Count) return;
			LanServerInfo server = _servers[_selectedServer];
			address = server.Address;
			port = server.Port;
			name = server.Name;
		}

		JoinServer(address, port, name);
	}

	private void JoinServer(string address, int port, string name)
	{
		// Minecraft-style: remember every server you join so it is one click away.
		bool already = SavedServersService.All.Any(s => s.Address == address && s.Port == port);
		if (!already) SavedServersService.Add(name, address, port);

		_statusLabel.Text = $"Joining {address}:{port}...";
		string exe = OS.GetExecutablePath();
		OS.Execute(exe, ["-lan-join", address, "-port", port.ToString()]);
		Globals.Singleton.Quit();
	}

	private bool _joiningHosted;

	private async void JoinHosted(EOSNetworkManager.LobbyInfo lobby)
	{
		if (_joiningHosted) return;
		if (!Guid.TryParseExact(lobby.ServerId, "D", out var server) || !int.TryParse(lobby.PlaceId, out int place) || place <= 0 || string.IsNullOrWhiteSpace(lobby.LobbyId))
		{
			_statusLabel.Text = "Invalid hosted lobby. Refresh the server list.";
			return;
		}
		if (!SiteAccount.Load())
		{
			_statusLabel.Text = "Sign in to GoScriptBuild before joining a hosted server.";
			return;
		}
		_joiningHosted = true;
		_statusLabel.Text = "Joining GoScriptBuild Cloud...";
		try
		{
			var url = await SiteAccount.RequestHostedJoinAsync(server, place, lobby.LobbyId, SiteAccount.Token,
				new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
			if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
			if (url == null) _statusLabel.Text = "Server starting. Try joining again shortly.";
			// The launcher starts the GoScriptBuild version this server runs (asking first if it must download one).
			else if (OS.CreateProcess(OS.GetExecutablePath(), ["--launcher", "join", url]) <= 0) _statusLabel.Text = "Could not launch the client.";
			else Globals.Singleton.Quit();
		}
		catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
		{
			if (GodotObject.IsInstanceValid(_statusLabel)) _statusLabel.Text = "Could not join. Check your sign-in and refresh the server list.";
		}
		finally { _joiningHosted = false; }
	}

	public void Open()
	{
		Visible = true;
		_statusLabel.Text = "Choose LAN, Internet or Saved, or enter an address.";
	}
}
