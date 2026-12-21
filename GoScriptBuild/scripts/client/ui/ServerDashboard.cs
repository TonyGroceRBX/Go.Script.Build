// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// LAUNCHER-ADD: standalone server dashboard (no Creator/DebugServer needed).

using Godot;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Shared;
using System;
using System.Collections.Generic;

namespace GoScriptBuild.Client.UI;

/// <summary>
/// A lightweight dashboard for a locally-hosted server. Reads the live player
/// list directly from the running world and lets the host kick, ban (timed or
/// permanent) and unban players. Runs inside the server process.
/// </summary>
public partial class ServerDashboard : Window
{
	private VBoxContainer _playerRows = null!;
	private VBoxContainer _banRows = null!;
	private Label _statusLabel = null!;
	private Timer _timer = null!;

	public override void _Ready()
	{
		Title = "Server Dashboard";
		MinSize = new Vector2I(560, 480);

		VBoxContainer root = new();
		root.AddChild(GoScriptBuild.Look.GsbLook.Title("Server"));
		_statusLabel = new Label { Text = "Server running" };
		root.AddChild(_statusLabel);

		root.AddChild(new HSeparator());
		root.AddChild(new Label { Text = "Connected Players", CustomMinimumSize = new(0, 22) });
		ScrollContainer pScroll = new() { CustomMinimumSize = new(520, 200), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		_playerRows = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		pScroll.AddChild(_playerRows);
		root.AddChild(pScroll);

		root.AddChild(new Label { Text = "Banned Players", CustomMinimumSize = new(0, 22) });
		ScrollContainer bScroll = new() { CustomMinimumSize = new(520, 140), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		_banRows = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		bScroll.AddChild(_banRows);
		root.AddChild(bScroll);

		Button hide = new() { Text = "Hide (server keeps running)" };
		hide.Pressed += () => Visible = false;
		root.AddChild(hide);

		AddChild(GoScriptBuild.Look.GsbLook.Frame(root));

		_timer = new Timer { WaitTime = 2.0, Autostart = true };
		_timer.Timeout += Refresh;
		AddChild(_timer);

		Visible = false;
		Refresh();
	}

	private void Refresh()
	{
		World? world = World.Current;
		if (world == null)
		{
			_statusLabel.Text = "No world";
			return;
		}

		Player[] players = world.Players.GetPlayers();
		_statusLabel.Text = players.Length == 0
			? "Server running - no players connected"
			: $"Server running - {players.Length} player(s) connected";
		if (GoScriptBuild.Hosting.RouterPort.Status.Length > 0) _statusLabel.Text += "\n" + GoScriptBuild.Hosting.RouterPort.Status; // GSB

		foreach (Node child in _playerRows.GetChildren()) child.QueueFree();
		foreach (Player plr in players)
		{
			HBoxContainer row = new();
			bool host = plr.PeerID == 1;
			Label name = new()
			{
				Text = host ? $"{plr.Name} (Host)  -  {plr.NetworkPing}ms" : $"{plr.Name}  -  {plr.NetworkPing}ms",
				CustomMinimumSize = new(260, 0),
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
			};
			row.AddChild(name);
			if (!host)
			{
				Button kick = new() { Text = "Kick" };
				kick.Pressed += () => { plr.Kick("You have been kicked by the server admin."); Refresh(); };
				row.AddChild(kick);
				Button ban = new() { Text = "Ban" };
				ban.Pressed += () => PromptBan(plr);
				row.AddChild(ban);
			}
			_playerRows.AddChild(row);
		}

		foreach (Node child in _banRows.GetChildren()) child.QueueFree();
		List<(int UserID, string Username, string Reason, long Expiry)> bans = world.Players.GetBans();
		foreach ((int uid, string uname, string reason, long expiry) in bans)
		{
			HBoxContainer row = new();
			string exp = expiry > 0
				? DateTimeOffset.FromUnixTimeSeconds(expiry).LocalDateTime.ToString("g")
				: "Permanent";
			Label label = new()
			{
				Text = $"{uname}  -  {exp}",
				CustomMinimumSize = new(360, 0),
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
			};
			row.AddChild(label);
			Button unban = new() { Text = "Unban" };
			unban.Pressed += () => { world.Players.RemoveBan(uid); Refresh(); };
			row.AddChild(unban);
			_banRows.AddChild(row);
		}
	}

	private void PromptBan(Player plr)
	{
		AcceptDialog dialog = new() { Title = "Ban " + plr.Name, OkButtonText = "Ban" };
		VBoxContainer box = new();
		LineEdit reason = new() { PlaceholderText = "Reason (optional)", CustomMinimumSize = new(280, 0) };
		HBoxContainer durationRow = new();
		durationRow.AddChild(new Label { Text = "Duration (min, 0 = permanent)", CustomMinimumSize = new(200, 0) });
		SpinBox duration = new() { MinValue = 0, MaxValue = 525600, Value = 0, Step = 1, CustomMinimumSize = new(120, 0) };
		durationRow.AddChild(duration);
		box.AddChild(reason);
		box.AddChild(durationRow);
		dialog.AddChild(box);
		World? world = World.Current;
		dialog.Confirmed += () =>
		{
			long expiry = duration.Value > 0
				? DateTimeOffset.UtcNow.ToUnixTimeSeconds() + (long)duration.Value * 60
				: 0;
			if (world != null)
			{
				world.Players.AddBan(plr.UserID, plr.Name, reason.Text, expiry);
			}
			plr.Kick(string.IsNullOrWhiteSpace(reason.Text) ? "You have been banned." : "You have been banned: " + reason.Text);
			Refresh();
		};
		AddChild(dialog);
		reason.GrabFocus();
		dialog.PopupCentered();
	}

	public void Open()
	{
		Visible = true;
		Refresh();
	}
}