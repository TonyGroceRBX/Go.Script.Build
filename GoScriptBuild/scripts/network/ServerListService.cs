// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// LAUNCHER-ADD: configurable server lists (Google Sheets + Apps Script).

using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GoScriptBuild.Networking;

/// <summary>
/// Holds one or more server-list URLs (e.g. Google Apps Script web apps that
/// read a Google Sheet only the owner can edit). Everyone opening the launcher
/// sees the same lists. Players can add/save their own list URLs too. Falls back
/// to the built-in directory if no list is configured.
/// </summary>
public static class ServerListService
{
	private const string FilePath = "user://server_list_urls.txt";

	private static string[] LoadUrls()
	{
		try
		{
			string path = ProjectSettings.GlobalizePath(FilePath);
			if (!File.Exists(path)) return [];
			return File.ReadAllLines(path)
				.Select(l => l.Trim())
				.Where(l => !string.IsNullOrWhiteSpace(l))
				.ToArray();
		}
		catch (Exception e)
		{
			GD.PushError("Failed to read server list URLs: " + e.Message);
			return [];
		}
	}

	private static void SaveUrls(IEnumerable<string> urls)
	{
		try
		{
			string path = ProjectSettings.GlobalizePath(FilePath);
			string? dir = Path.GetDirectoryName(path);
			if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
			File.WriteAllLines(path, urls.Select(u => u.Trim()).Where(u => !string.IsNullOrWhiteSpace(u)));
		}
		catch (Exception e)
		{
			GD.PushError("Failed to save server list URLs: " + e.Message);
		}
	}

	/// <summary>Configured list URLs (one per line). Empty = use built-in directory.</summary>
	public static IReadOnlyList<string> Urls => LoadUrls();

	public static bool HasUrls => LoadUrls().Length > 0;

	public static void Add(string url)
	{
		if (string.IsNullOrWhiteSpace(url)) return;
		List<string> urls = LoadUrls().ToList();
		string trimmed = url.Trim();
		if (urls.Any(u => u.Equals(trimmed, StringComparison.OrdinalIgnoreCase))) return;
		urls.Add(trimmed);
		SaveUrls(urls);
	}

	public static void Remove(string url)
	{
		List<string> urls = LoadUrls().ToList();
		if (urls.RemoveAll(u => u.Equals(url.Trim(), StringComparison.OrdinalIgnoreCase)) > 0)
			SaveUrls(urls);
	}

	public static void Clear() => SaveUrls([]);

	/// <summary>Fetches and merges the lists from every configured URL (deduped by address:port).</summary>
	public static async Task<IReadOnlyList<LanServerInfo>> FetchAsync(CancellationToken cancellationToken = default)
	{
		string[] urls = LoadUrls();
		if (urls.Length == 0)
			return await LanServerDiscoveryHost.DiscoverPublicAsync(cancellationToken);

		Dictionary<string, LanServerInfo> merged = new();
		foreach (string url in urls)
		{
			try
			{
				foreach (LanServerInfo info in await LanServerDiscoveryHost.DiscoverFromUrlAsync(url, cancellationToken))
					merged.TryAdd($"{info.Address}:{info.Port}", info);
			}
			catch (Exception e)
			{
				GD.PushError($"Failed to fetch server list {url}: {e.Message}");
			}
		}
		return merged.Values.ToList();
	}
}