// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace GoScriptBuild.Networking;

public sealed class SavedServer
{
	public string Name { get; set; } = "";
	public string Address { get; set; } = "";
	public int Port { get; set; } = 24221;
}

/// <summary>
/// Minecraft-style saved server list persisted on the client. Each entry can be
/// pinged to show online/offline status and current player counts.
/// </summary>
public static class SavedServersService
{
	private const string FilePath = "user://saved_servers.txt";
	private static readonly List<SavedServer> _servers = [];
	private static bool _loaded;

	private static void EnsureLoaded()
	{
		if (_loaded) return;
		_loaded = true;
		try
		{
			string path = ProjectSettings.GlobalizePath(FilePath);
			if (!File.Exists(path)) return;
			foreach (string line in File.ReadAllLines(path))
			{
				if (string.IsNullOrWhiteSpace(line)) continue;
				string[] p = line.Split('\t');
				if (p.Length < 3) continue;
				if (!int.TryParse(p[2], out int port)) continue;
				_servers.Add(new SavedServer { Name = p[0], Address = p[1], Port = port });
			}
		}
		catch (Exception e)
		{
			GD.PushError("Failed to load saved servers: " + e.Message);
		}
	}

	private static void Save()
	{
		try
		{
			string path = ProjectSettings.GlobalizePath(FilePath);
			string? dir = Path.GetDirectoryName(path);
			if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
			File.WriteAllLines(path, _servers.Select(s => $"{s.Name}\t{s.Address}\t{s.Port}"));
		}
		catch (Exception e)
		{
			GD.PushError("Failed to save servers: " + e.Message);
		}
	}

	public static IReadOnlyList<SavedServer> All
	{
		get { EnsureLoaded(); return _servers; }
	}

	public static SavedServer Add(string name, string address, int port)
	{
		EnsureLoaded();
		SavedServer server = new()
		{
			Name = string.IsNullOrWhiteSpace(name) ? $"{address}:{port}" : name.Trim(),
			Address = address.Trim(),
			Port = port
		};
		_servers.Add(server);
		Save();
		return server;
	}

	public static void Remove(SavedServer server)
	{
		EnsureLoaded();
		if (_servers.Remove(server)) Save();
	}

	/// <summary>
	/// Pings a saved server using the LAN discovery protocol (UDP). Returns true
	/// if the host answered. Works for ENet (UDP) game servers, unlike a TCP
	/// connect. Note: for internet servers the host must also expose the
	/// discovery port (UDP 24222) for online status to show.
	/// </summary>
	public static async Task<bool> IsOnlineAsync(SavedServer server, int timeoutMs = 1500)
	{
		return await LanServerDiscoveryHost.PingAsync(server.Address, timeoutMs) != null;
	}
}