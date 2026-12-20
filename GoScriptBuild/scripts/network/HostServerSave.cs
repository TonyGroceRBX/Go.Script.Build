// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// LAUNCHER-ADD: persist a hosted server so it can be restarted quickly.

using Godot;
using System;
using System.IO;
using System.Text.Json;

namespace GoScriptBuild.Networking;

/// <summary>Saved host configuration, persisted so a server can be restarted.</summary>
public sealed class HostServerConfig
{
	public string Name { get; set; } = "My Server";
	public string Genre { get; set; } = GoScriptBuild.Worlds.WorldGenres.Default;
	public int MaxPlayers { get; set; } = 32;
	public int Port { get; set; } = 24221;
	public string WorldFile { get; set; } = "";
}

/// <summary>
/// Stores the last hosted server (packed world + config) under user:// so the
/// host can restart it with one click. Clients that saved the public IP:port can
/// rejoin after the host restarts on the same port.
/// </summary>
public static class HostServerSave
{
	private const string DirName = "host_server";

	private static string DirPath => ProjectSettings.GlobalizePath("user://" + DirName);
	private static string ConfigPath => Path.Join(DirPath, "server.json");
	private static string WorldZipPath => Path.Join(DirPath, "world.zip");

	public static bool HasSave => File.Exists(ConfigPath) && File.Exists(WorldZipPath);

	public static HostServerConfig? Load()
	{
		try
		{
			if (!File.Exists(ConfigPath)) return null;
			return JsonSerializer.Deserialize<HostServerConfig>(File.ReadAllText(ConfigPath));
		}
		catch (Exception e)
		{
			GD.PushError("Failed to load host save: " + e.Message);
			return null;
		}
	}

	/// <summary>Persists the config and copies the packed world zip into the save dir.</summary>
	public static void Save(HostServerConfig config, string packedZipPath)
	{
		try
		{
			if (!Directory.Exists(DirPath)) Directory.CreateDirectory(DirPath);
			File.WriteAllText(ConfigPath, JsonSerializer.Serialize(config));
			if (!string.IsNullOrWhiteSpace(packedZipPath) && File.Exists(packedZipPath))
				File.Copy(packedZipPath, WorldZipPath, true);
		}
		catch (Exception e)
		{
			GD.PushError("Failed to save host server: " + e.Message);
		}
	}

	public static string WorldZip => WorldZipPath;

	public static void Clear()
	{
		try
		{
			if (File.Exists(ConfigPath)) File.Delete(ConfigPath);
			if (File.Exists(WorldZipPath)) File.Delete(WorldZipPath);
		}
		catch (Exception e)
		{
			GD.PushError("Failed to clear host save: " + e.Message);
		}
	}
}