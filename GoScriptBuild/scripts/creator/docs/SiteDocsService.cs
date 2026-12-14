// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using GoScriptBuild.Shared;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace GoScriptBuild.Creator.Docs;

/// <summary>
/// Pulls the Luau reference and the Go.Script.Build docs index from the website
/// into the project cache (.gsb/docs), so the Creator works offline afterwards.
/// The site serves the files under /luau-docs/ as plain JSON.
/// </summary>
public static class SiteDocsService
{
	private static readonly GSBHttpClient _client = new();

	public static IReadOnlyList<DocsTopic> Topics => _topics;
	public static string? LastError { get; private set; }
	public static string CacheFolderFor(string projectFolder) => Path.Combine(projectFolder, ".gsb", "docs", "luau");

	private static readonly List<DocsTopic> _topics = [];

	public static async Task<int> PullAsync(string projectFolder)
	{
		LastError = null;
		if (string.IsNullOrWhiteSpace(projectFolder))
		{
			LastError = "Open a project first.";
			return 0;
		}

		string cache = CacheFolderFor(projectFolder);
		Directory.CreateDirectory(cache);

		try
		{
			string baseUrl = Globals.ApiEndpoint.TrimEnd('/') + "/luau-docs/";
			string indexJson = await _client.GetStringAsync(baseUrl + "index.json");

			using JsonDocument index = JsonDocument.Parse(indexJson);
			if (index.RootElement.ValueKind != JsonValueKind.Array)
			{
				LastError = "The docs index is not a list.";
				return 0;
			}

			File.WriteAllText(Path.Combine(cache, "index.json"), indexJson);

			int saved = 0;
			foreach (JsonElement item in index.RootElement.EnumerateArray())
			{
				string slug = item.TryGetProperty("slug", out JsonElement s) ? s.GetString() ?? "" : "";
				if (slug.Length == 0) continue;

				try
				{
					string topicJson = await _client.GetStringAsync(baseUrl + slug + ".json");
					File.WriteAllText(Path.Combine(cache, slug + ".json"), topicJson);
					saved++;
				}
				catch (Exception e)
				{
					GSB.PrintErr($"Docs topic {slug} failed: {e.Message}");
				}
			}

			LoadCache(projectFolder);
			GSB.Print($"Pulled {saved} Luau docs topic(s) from {baseUrl}");
			return saved;
		}
		catch (Exception e)
		{
			LastError = e.Message;
			GSB.PrintErr("Docs pull failed: " + e.Message);
			return 0;
		}
	}

	/// <summary>Reads the cached index so search works without a network call.</summary>
	public static int LoadCache(string projectFolder)
	{
		_topics.Clear();
		if (string.IsNullOrWhiteSpace(projectFolder)) return 0;

		string indexJsonPath = Path.Combine(CacheFolderFor(projectFolder), "index.json");
		if (!File.Exists(indexJsonPath)) return 0;

		try
		{
			using JsonDocument index = JsonDocument.Parse(File.ReadAllText(indexJsonPath));
			if (index.RootElement.ValueKind != JsonValueKind.Array) return 0;

			foreach (JsonElement item in index.RootElement.EnumerateArray())
			{
				_topics.Add(new DocsTopic(
					item.TryGetProperty("slug", out JsonElement a) ? a.GetString() ?? "" : "",
					item.TryGetProperty("title", out JsonElement b) ? b.GetString() ?? "" : "",
					item.TryGetProperty("cat", out JsonElement c) ? c.GetString() ?? "" : "",
					item.TryGetProperty("summary", out JsonElement d) ? d.GetString() ?? "" : "",
					item.TryGetProperty("siteUrl", out JsonElement e) ? e.GetString() ?? "" : "",
					item.TryGetProperty("text", out JsonElement f) ? f.GetString() ?? "" : ""));
			}
		}
		catch (Exception e)
		{
			GSB.PrintErr("Could not read the docs cache: " + e.Message);
		}

		return _topics.Count;
	}

	/// <summary>Simple text search over the cached Luau reference.</summary>
	public static List<DocsTopic> Search(string query, int limit = 20)
	{
		string needle = (query ?? "").Trim().ToLowerInvariant();
		if (needle.Length == 0) return [];
		return [.. _topics
			.Where(t => t.Title.ToLowerInvariant().Contains(needle) || t.Summary.ToLowerInvariant().Contains(needle) || t.Text.ToLowerInvariant().Contains(needle))
			.Take(limit)];
	}
}

public sealed record DocsTopic(string Slug, string Title, string Category, string Summary, string SiteUrl, string Text);
