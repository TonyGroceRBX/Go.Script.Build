// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// LAUNCHER-ADD: configurable server list (Google Sheets + Apps Script).

using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GoScriptBuild.Networking;

/// <summary>
/// Holds the URL of a hosted server list (e.g. a Google Apps Script web app
/// that reads a Google Sheet only the owner can edit). Everyone opening the
/// launcher sees the same list. Falls back to the built-in directory if unset.
/// </summary>
public static class ServerListService
{
	private const string FilePath = "user://server_list_url.txt";

	public static string? Url
	{
		get
		{
			try
			{
				string path = ProjectSettings.GlobalizePath(FilePath);
				if (!File.Exists(path)) return null;
				string value = File.ReadAllText(path).Trim();
				return string.IsNullOrWhiteSpace(value) ? null : value;
			}
			catch (Exception e)
			{
				GD.PushError("Failed to read server list URL: " + e.Message);
				return null;
			}
		}
		set
		{
			try
			{
				string path = ProjectSettings.GlobalizePath(FilePath);
				string? dir = Path.GetDirectoryName(path);
				if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
				File.WriteAllText(path, value?.Trim() ?? "");
			}
			catch (Exception e)
			{
				GD.PushError("Failed to save server list URL: " + e.Message);
			}
		}
	}

	/// <summary>Fetches the list from the configured URL, or the built-in directory if none is set.</summary>
	public static async Task<IReadOnlyList<LanServerInfo>> FetchAsync(CancellationToken cancellationToken = default)
	{
		string? url = Url;
		if (!string.IsNullOrWhiteSpace(url))
			return await LanServerDiscoveryHost.DiscoverFromUrlAsync(url, cancellationToken);
		return await LanServerDiscoveryHost.DiscoverPublicAsync(cancellationToken);
	}

	public static bool HasUrl => !string.IsNullOrWhiteSpace(Url);
}