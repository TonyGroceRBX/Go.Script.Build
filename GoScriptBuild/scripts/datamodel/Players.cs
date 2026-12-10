// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using GoScriptBuild.Datamodel.Services;
using GoScriptBuild.Networking;
using GoScriptBuild.Scripting;
using GoScriptBuild.Shared;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GoScriptBuild.Datamodel;

[Static("Players")]
public sealed partial class Players : Instance
{
	private bool _playerCollisionEnabled = true;
	private bool _useServerAuthority = true;
	private bool _autoNetworkOwnership = false;

	[ScriptProperty]
	public Player LocalPlayer { get; private set; } = null!;

	[Editable, ScriptProperty]
	public bool PlayerCollisionEnabled
	{
		get => _playerCollisionEnabled;
		set
		{
			_playerCollisionEnabled = value;
			OnPropertyChanged();
		}
	}

	[Editable]
	public bool UseServerAuthority
	{
		get => _useServerAuthority;
		set
		{
			_useServerAuthority = value;
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty, DefaultValue(false)]
	public bool AutoNetworkOwnership
	{
		get => _autoNetworkOwnership;
		set
		{
			_autoNetworkOwnership = value;
			OnPropertyChanged();
		}
	}

	[ScriptProperty]
	public GSBSignal<Player> PlayerAdded { get; private set; } = new();

	[ScriptProperty]
	public GSBSignal<Player> PlayerRemoved { get; private set; } = new();

	[ScriptProperty]
	public int PlayersCount => GetChildren().Count(c => c is Player plr && plr.IsReady);

	/// <summary>
	/// Get current player count including connecting
	/// </summary>
	public int AbsolutePlayersCount => GetChildren().Count(c => c is Player plr);

	internal readonly Dictionary<int, Player> PeerIDToPlayer = [];
	public readonly Dictionary<int, Player> _idToPlayer = [];

	/// <summary>
	/// Get Player from Peer ID. This should only be called on server, as peer is not guaranteed to be available on clients. 
	/// </summary>
	/// <param name="peerID"></param>
	/// <returns></returns>
	internal Player? GetPlayerFromPeerID(int peerID)
	{
		if (PeerIDToPlayer.TryGetValue(peerID, out Player? player)) return player;
		return null;
	}

	internal int[] GetPlayerIDArray()
	{
		List<int> ids = [];

		foreach (Instance n in GetChildren())
		{
			if (n is Player plr)
			{
				ids.Add(plr.UserID);
			}
		}

		return [.. ids];
	}

	[ScriptMethod]
	public Player[] GetPlayers()
	{
		List<Player> plrs = [];

		foreach (Instance n in GetChildren())
		{
			if (n is Player plr && plr.IsReady)
			{
				plrs.Add(plr);
			}
		}

		return [.. plrs];
	}

	[ScriptMethod]
	public Player? GetPlayer(string username)
	{
		return FindChild<Player>(username);
	}

	[ScriptMethod]
	public Player? GetPlayerByID(int userID)
	{
		if (_idToPlayer.TryGetValue(userID, out Player? player)) return player;

		// fallback: Find from each players
		foreach (Player plr in GetPlayers())
		{
			if (plr.UserID == userID)
			{
				// cache the result
				_idToPlayer[userID] = plr;
				return plr;
			}
		}
		return null;
	}

	internal void InvokePlayerAdded(Player player)
	{
		Rpc(nameof(OnPlayerAdded), player.Name);
	}

	internal void InvokePlayerRemoved(Player player)
	{
		Rpc(nameof(OnPlayerRemoved), player.Name);
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable, CallLocal = true)]
	private void OnPlayerAdded(string username)
	{
		Player? plr = GetPlayer(username);

		if (plr != null)
		{
			PeerIDToPlayer.TryAdd(plr.PeerID, plr);
			_idToPlayer.Add(plr.UserID, plr);
			PlayerAdded.Invoke(plr);
		}
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable, CallLocal = true)]
	private void OnPlayerRemoved(string username)
	{
		Player? plr = GetPlayer(username);

		if (plr != null)
		{
			PeerIDToPlayer.Remove(plr.PeerID);
			_idToPlayer.Remove(plr.UserID);
			Root.RemoveNetTimeline(plr.PeerID);
			PlayerRemoved.Invoke(plr);
		}
	}

	// Request Localplayer from the server
	internal void ReqLocalPlayer()
	{
		RpcId(1, nameof(NetReqLocalPlayer));
	}

	[NetRpc(AuthorityMode.Any, CallLocal = false, TransferMode = TransferMode.Reliable)]
	private void NetReqLocalPlayer()
	{
		int peerID = RemoteSenderId;
		Player? plr = GetPlayerFromPeerID(peerID);
		if (plr != null)
		{
			RpcId(peerID, nameof(NetRecvLocalPlayer), plr.Name);
		}
		else
		{
			Root.Network.DisconnectPeer(peerID, "INTERNAL BUG: Player not found on server, please rejoin", NetworkService.DisconnectionCodeEnum.PlayerNotFound);
		}
	}

	[NetRpc(AuthorityMode.Server, CallLocal = false, TransferMode = TransferMode.Reliable)]
	private void NetRecvLocalPlayer(string plrName)
	{
		LocalPlayer = FindChild<Player>(plrName)!;
		if (LocalPlayer == null)
		{
			Root.Network.DisconnectSelf("INTERNAL BUG: Player not found, please rejoin", NetworkService.DisconnectionCodeEnum.PlayerNotFound);
			return;
		}
		LocalPlayer.OnNetReady();
		Root.Network.OnLocalPlayerReady();
	}

	internal void AdminKick(string username)
	{
		if (GetPlayer(username) is Player plr)
		{
			plr.AdminKick();
		}
	}

	internal void AdminBan(string username, string reason, long durationMinutes = 0)
	{
		if (GetPlayer(username) is Player plr)
		{
			plr.AdminBan(reason, durationMinutes);
		}
	}

	internal void AdminUnban(string username)
	{
		if (GetPlayer(username) is Player plr)
		{
			plr.AdminUnban();
			return;
		}
		// Offline unban by username: find matching ban entry
		EnsureBansLoaded();
		foreach (var kv in _bans)
		{
			if (string.Equals(kv.Value.Username, username, StringComparison.OrdinalIgnoreCase))
			{
				RemoveBan(kv.Key);
				return;
			}
		}
	}

	// === Ban list (persisted to a simple line-based file per project) ===

	private readonly Dictionary<int, (string Username, string Reason, long Expiry)> _bans = [];
	private bool _bansLoaded = false;

	private string BanFilePath => Root?.Network?.BanFilePath ?? string.Empty;

	private void EnsureBansLoaded()
	{
		if (_bansLoaded) return;
		_bansLoaded = true;

		string path = BanFilePath;
		if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;

		try
		{
			foreach (string line in File.ReadAllLines(path))
			{
				if (string.IsNullOrWhiteSpace(line)) continue;
				string[] parts = line.Split('\t');
				if (parts.Length < 2) continue;
				if (!int.TryParse(parts[0], out int userID)) continue;
				string username = parts.Length > 1 ? parts[1] : "";
				string reason = parts.Length > 2 ? parts[2] : "";
				long expiry = parts.Length > 3 && long.TryParse(parts[3], out long exp) ? exp : 0;
				_bans[userID] = (username, reason, expiry);
			}
		}
		catch (Exception e)
		{
			GSB.PrintErr("Failed to load ban list: ", e);
		}
	}

	public bool IsBanned(int userID, out string reason)
	{
		EnsureBansLoaded();
		if (_bans.TryGetValue(userID, out (string Username, string Reason, long Expiry) ban))
		{
			if (ban.Expiry > 0 && DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= ban.Expiry)
			{
				// Ban expired
				_bans.Remove(userID);
				SaveBans();
				reason = "";
				return false;
			}
			reason = ban.Reason;
			return true;
		}
		reason = "";
		return false;
	}

	public int BanCount
	{
		get { EnsureBansLoaded(); return _bans.Count; }
	}

	/// <summary>Returns a snapshot of active bans (userID, username, reason, expiry unix seconds; 0 = permanent).</summary>
	public List<(int UserID, string Username, string Reason, long Expiry)> GetBans()
	{
		EnsureBansLoaded();
		List<(int, string, string, long)> result = [];
		long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		foreach ((int id, (string Username, string Reason, long Expiry) ban) in _bans)
		{
			if (ban.Expiry > 0 && now >= ban.Expiry) continue;
			result.Add((id, ban.Username, ban.Reason, ban.Expiry));
		}
		return result;
	}

	/// <summary>Adds a ban. expiryUnixSeconds of 0 means permanent.</summary>
	internal void AddBan(int userID, string username, string reason, long expiryUnixSeconds = 0)
	{
		_bans[userID] = (username, reason, expiryUnixSeconds);
		SaveBans();
	}

	internal void RemoveBan(int userID)
	{
		if (_bans.Remove(userID))
		{
			SaveBans();
		}
	}

	private void SaveBans()
	{
		string path = BanFilePath;
		if (string.IsNullOrWhiteSpace(path)) return;

		try
		{
			string? dir = Path.GetDirectoryName(path);
			if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
			{
				Directory.CreateDirectory(dir);
			}

			List<string> lines = [.. _bans.Select(kv => $"{kv.Key}\t{kv.Value.Username}\t{kv.Value.Reason}\t{kv.Value.Expiry}")];
			File.WriteAllLines(path, lines);
		}
		catch (Exception e)
		{
			GSB.PrintErr("Failed to save ban list: ", e);
		}
	}
}
