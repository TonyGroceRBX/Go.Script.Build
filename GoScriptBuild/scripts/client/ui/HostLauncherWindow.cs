// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// LAUNCHER-ADD: standalone host launcher (no full Creator UI).

using Godot;
using GoScriptBuild.Shared;
using GoScriptBuild.Formats;
using GoScriptBuild.Networking;
using System.Collections.Generic;
using System.IO;

namespace GoScriptBuild.Client.UI;

/// <summary>
/// A minimal host launcher: pick a world, set options, and start a dedicated
/// server that opens its own dashboard. The server is saved so it can be
/// restarted with one click; clients join by public IP:port.
/// </summary>
public partial class HostLauncherWindow : Window
{
	private LineEdit _worldPath = null!;
	private LineEdit _name = null!;
	private LineEdit _genre = null!;
	private SpinBox _max = null!;
	private SpinBox _port = null!;
	private Label _status = null!;
	private Button _restart = null!;

	public override void _Ready()
	{
		Title = "GoScriptBuild Host";
		MinSize = new Vector2I(560, 400);

		VBoxContainer root = new();
		root.AddChild(new Label { Text = "Host a Server", CustomMinimumSize = new(0, 30) });

		HBoxContainer worldRow = new();
		worldRow.AddChild(new Label { Text = "World file", CustomMinimumSize = new(90, 0) });
		_worldPath = new LineEdit { PlaceholderText = "Pick a .gsbpacked / .gsb / .gsbproj", CustomMinimumSize = new(320, 0), Editable = false };
		worldRow.AddChild(_worldPath);
		Button browse = new() { Text = "Browse" };
		browse.Pressed += OnBrowse;
		worldRow.AddChild(browse);
		root.AddChild(worldRow);

		HBoxContainer nameRow = new();
		nameRow.AddChild(new Label { Text = "Server name", CustomMinimumSize = new(90, 0) });
		_name = new LineEdit { Text = "My Server", CustomMinimumSize = new(240, 0) };
		nameRow.AddChild(_name);
		root.AddChild(nameRow);

		HBoxContainer genreRow = new();
		genreRow.AddChild(new Label { Text = "Genre", CustomMinimumSize = new(90, 0) });
		_genre = new LineEdit { Text = GoScriptBuild.Worlds.WorldGenres.Default, CustomMinimumSize = new(160, 0) };
		genreRow.AddChild(_genre);
		OptionButton presets = new() { CustomMinimumSize = new(140, 0) };
		foreach (string p in GoScriptBuild.Worlds.WorldGenres.All) presets.AddItem(p); // GSB: the website's genres
		presets.ItemSelected += idx =>
		{
			string c = presets.GetItemText((int)idx);
			if (c == "Custom...") { _genre.GrabFocus(); _genre.SelectAll(); }
			else _genre.Text = c;
			presets.Selected = -1;
		};
		genreRow.AddChild(presets);
		root.AddChild(genreRow);

		HBoxContainer optRow = new();
		optRow.AddChild(new Label { Text = "Max players", CustomMinimumSize = new(90, 0) });
		_max = new SpinBox { MinValue = 1, MaxValue = 10000, Value = 32, Step = 1, CustomMinimumSize = new(120, 0) };
		optRow.AddChild(_max);
		optRow.AddChild(new Label { Text = "Port", CustomMinimumSize = new(60, 0) });
		_port = new SpinBox { MinValue = 1, MaxValue = 65535, Value = 24221, Step = 1, CustomMinimumSize = new(120, 0) };
		optRow.AddChild(_port);
		root.AddChild(optRow);

		// Pre-fill from the saved server, if any.
		HostServerConfig? saved = HostServerSave.HasSave ? HostServerSave.Load() : null;
		if (saved != null)
		{
			_worldPath.Text = saved.WorldFile;
			_name.Text = saved.Name;
			_genre.Text = saved.Genre;
			_max.Value = saved.MaxPlayers;
			_port.Value = saved.Port;
		}

		_status = new Label { Text = "" };
		root.AddChild(_status);

		Button start = new() { Text = "Start Server", ThemeTypeVariation = "WorkshopAction", CustomMinimumSize = new(0, 40) };
		start.Pressed += OnStart;
		root.AddChild(start);

		HBoxContainer saveRow = new();
		Button save = new() { Text = "Save Server", CustomMinimumSize = new(0, 36), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		save.Pressed += OnSave;
		saveRow.AddChild(save);
		Button copyIp = new() { Text = "Copy IP", CustomMinimumSize = new(0, 36), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		copyIp.Pressed += OnCopyIp;
		saveRow.AddChild(copyIp);
		root.AddChild(saveRow);

		_restart = new Button { Text = "Restart Saved Server", CustomMinimumSize = new(0, 36), Disabled = saved == null };
		_restart.Pressed += OnRestartSaved;
		root.AddChild(_restart);

		root.AddChild(new Label
		{
			Text = "For players over the internet: forward this port on your router and share your public IP:port. Local players can join by the IP shown in the dashboard.",
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			CustomMinimumSize = new(0, 40)
		});

		AddChild(GoScriptBuild.Look.GsbLook.Frame(root, start));
	}

	private void OnBrowse()
	{
		FileDialog dialog = new()
		{
			Title = "Select a world",
			Access = FileDialog.AccessEnum.Filesystem,
			Filters = ["*.gsbpacked", "*.gsb", "*.gsbproj"]
		};
		dialog.FileSelected += path => _worldPath.Text = path;
		AddChild(dialog);
		dialog.PopupCentered();
	}

	private HostServerConfig CurrentConfig()
	{
		return new HostServerConfig
		{
			Name = string.IsNullOrWhiteSpace(_name.Text) ? "My Server" : _name.Text,
			Genre = string.IsNullOrWhiteSpace(_genre.Text) ? GoScriptBuild.Worlds.WorldGenres.Default : _genre.Text,
			MaxPlayers = (int)_max.Value,
			Port = (int)_port.Value,
			WorldFile = _worldPath.Text
		};
	}

	private async void OnStart()
	{
		if (string.IsNullOrWhiteSpace(_worldPath.Text))
		{
			_status.Text = "Pick a world file first.";
			return;
		}
		string worldFile = _worldPath.Text;
		string projectFolder = Path.GetDirectoryName(worldFile) ?? "";
		if (!File.Exists(Path.Join(projectFolder, "project.gsbproj")))
		{
			_status.Text = "That folder has no project.gsbproj.";
			return;
		}

		string? zipPath = await PackWorld(projectFolder);
		if (zipPath == null) return;

		HostServerConfig config = CurrentConfig();
		HostServerSave.Save(config, zipPath);
		LaunchServer(zipPath, config);
	}

	private async void OnSave()
	{
		if (string.IsNullOrWhiteSpace(_worldPath.Text))
		{
			_status.Text = "Pick a world file first.";
			return;
		}
		string projectFolder = Path.GetDirectoryName(_worldPath.Text) ?? "";
		if (!File.Exists(Path.Join(projectFolder, "project.gsbproj")))
		{
			_status.Text = "That folder has no project.gsbproj.";
			return;
		}
		string? zipPath = await PackWorld(projectFolder);
		if (zipPath == null) return;
		HostServerSave.Save(CurrentConfig(), zipPath);
		_restart.Disabled = false;
		_status.Text = "Server saved. Use Restart Saved Server to launch it again.";
	}

	private async System.Threading.Tasks.Task<string?> PackWorld(string projectFolder)
	{
#if CREATOR
		_status.Text = "Packing world...";
		string zipPath = Path.Join(Path.GetTempPath(), "gsb_host_" + new System.DateTimeOffset(System.DateTime.Now).Millisecond + ".zip");
		try
		{
			await PackedFormat.PackProjectToFile(projectFolder, zipPath, null);
			return zipPath;
		}
		catch (System.Exception ex)
		{
			GSB.PrintErr("Host pack failed: ", ex);
			_status.Text = "Failed to pack world.";
			return null;
		}
#else
		_status.Text = "Hosting requires the Creator build.";
		return null;
#endif
	}

	private void OnCopyIp()
	{
		string[] ips = LanServerDiscoveryHost.GetLocalIPv4Addresses();
		string ip = ips.Length > 0 ? ips[0] : "127.0.0.1";
		DisplayServer.ClipboardSet($"{ip}:{_port.Value}");
		_status.Text = $"Copied {ip}:{_port.Value}";
	}

	private void OnRestartSaved()
	{
		HostServerConfig? config = HostServerSave.Load();
		if (config == null || !File.Exists(HostServerSave.WorldZip))
		{
			_status.Text = "No saved server to restart.";
			_restart.Disabled = true;
			return;
		}
		LaunchServer(HostServerSave.WorldZip, config);
	}

	private void LaunchServer(string worldZip, HostServerConfig config)
	{
		string exe = OS.GetExecutablePath();
		string dataDir = ProjectSettings.GlobalizePath("user://hostdata");
		List<string> args =
		[
			"-lan-dedicated", "-world", worldZip, "-port", config.Port.ToString(),
			"-lan-name", config.Name, "-lan-genre", config.Genre,
			"-maxplayers", config.MaxPlayers.ToString(),
			"-datadir", dataDir, "-banfile", Path.Join(dataDir, "bans.txt"), "-lan-dashboard"
		];
		_status.Text = "Starting server...";
		OS.Execute(exe, [.. args]);
		Globals.Singleton.Quit();
	}

	public void Open()
	{
		Visible = true;
	}
}
