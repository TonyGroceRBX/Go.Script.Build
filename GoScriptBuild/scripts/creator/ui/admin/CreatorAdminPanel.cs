// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Creator.Debugger;
using GoScriptBuild.Datamodel.Creator;
using GoScriptBuild.Schemas.Debugger;
using GoScriptBuild.Shared;
using System.Collections.Generic;

namespace GoScriptBuild.Creator.UI.Admin;

public partial class CreatorAdminPanel : Window
{
	private VBoxContainer _listContainer = null!;
	private Label _statusLabel = null!;
	private readonly Dictionary<string, HBoxContainer> _rows = [];

	public override void _Ready()
	{
		Title = "Server Admin";
		MinSize = new Vector2I(420, 320);
		Visible = false;

		VBoxContainer root = new();
		root.AddChild(new Label { Text = "Connected players", CustomMinimumSize = new(0, 24) });
		_statusLabel = new Label { Text = "No server running" };
		root.AddChild(_statusLabel);

		ScrollContainer scroll = new() { CustomMinimumSize = new(400, 220), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		_listContainer = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		scroll.AddChild(_listContainer);
		root.AddChild(scroll);

		Button close = new() { Text = "Close" };
		close.Pressed += () => Visible = false;
		root.AddChild(close);

		AddChild(root);

		DebugServer? debugServer = CreatorService.Singleton.DebugServer;
		if (debugServer != null)
		{
			debugServer.PlayerListReceived += OnPlayerListReceived;
		}
	}

	private string? CurrentDebugID
	{
		get
		{
			CreatorSession? session = CreatorService.CurrentSession;
			if (session != null && CreatorService.SessionToLocalTestID.TryGetValue(session, out string? id))
			{
				return id;
			}
			return null;
		}
	}

	private void OnPlayerListReceived(string debugID, IReadOnlyList<PlayerInfo> players)
	{
		GSB.CallOnMainThread(() => RefreshList(debugID, players));
	}

	private void RefreshList(string debugID, IReadOnlyList<PlayerInfo> players)
	{
		foreach (Node child in _listContainer.GetChildren())
		{
			child.QueueFree();
		}
		_rows.Clear();

		_statusLabel.Text = players.Count == 0
			? "No players connected"
			: $"{players.Count} player(s) connected";

		foreach (PlayerInfo plr in players)
		{
			HBoxContainer row = new();
			string label = plr.IsHost
				? $"{plr.Name} (Host)  -  {plr.Ping}ms"
				: $"{plr.Name}  -  {plr.Ping}ms";
			Label nameLabel = new()
			{
				Text = label,
				CustomMinimumSize = new(240, 0),
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
			};
			row.AddChild(nameLabel);

			if (!plr.IsHost)
			{
				Button kick = new() { Text = "Kick" };
				kick.Pressed += () => SendCommand(debugID, "kick", plr.Name, "");
				row.AddChild(kick);

				Button ban = new() { Text = "Ban" };
				ban.Pressed += () => SendCommand(debugID, "ban", plr.Name, "");
				row.AddChild(ban);
			}

			_listContainer.AddChild(row);
			_rows[plr.Name] = row;
		}
	}

	private void SendCommand(string debugID, string command, string username, string reason)
	{
		CreatorService.Singleton.DebugServer.SendAdminCommand(debugID, command, username, reason);
	}

	public void Open()
	{
		Visible = true;
	}
}