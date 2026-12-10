// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GoScriptBuild.Client.Social;

/// <summary>
/// Local, per-user friend emoji preferences (like nicknames). Stores the name of
/// a built-in chat emoji and shows its image next to friends' names in the
/// player list and leaderboard.
/// </summary>
public static class FriendEmojiService
{
	private const string FilePath = "user://friend_emojis.txt";
	private static readonly Dictionary<int, string> _map = [];
	private static bool _loaded;

	/// <summary>Fired when an emoji is changed for a user (userID).</summary>
	public static event Action<int>? Changed;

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
				if (p.Length < 2) continue;
				if (!int.TryParse(p[0], out int userID)) continue;
				_map[userID] = p[1];
			}
		}
		catch (Exception e)
		{
			GD.PushError("Failed to load friend emojis: " + e.Message);
		}
	}

	private static void Save()
	{
		try
		{
			string path = ProjectSettings.GlobalizePath(FilePath);
			string? dir = Path.GetDirectoryName(path);
			if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
			{
				Directory.CreateDirectory(dir);
			}
			File.WriteAllLines(path, _map.Select(kv => $"{kv.Key}\t{kv.Value}"));
		}
		catch (Exception e)
		{
			GD.PushError("Failed to save friend emojis: " + e.Message);
		}
	}

	public static string Get(int userID)
	{
		EnsureLoaded();
		return _map.TryGetValue(userID, out string? e) ? e : "";
	}

	public static void Set(int userID, string emojiName)
	{
		EnsureLoaded();
		emojiName = (emojiName ?? "").Trim();
		if (emojiName.Length > 32) emojiName = emojiName[..32];
		if (string.IsNullOrEmpty(emojiName))
		{
			_map.Remove(userID);
		}
		else
		{
			_map[userID] = emojiName;
		}
		Save();
		Changed?.Invoke(userID);
	}

	/// <summary>
	/// Creates an image badge for the given user's chosen emoji, or null if none
	/// is set / the emoji no longer exists. Insert it next to a name label.
	/// </summary>
	public static TextureRect? CreateBadge(int userID, float size)
	{
		string name = Get(userID);
		if (string.IsNullOrEmpty(name)) return null;
		if (!ChatService.BuiltInEmojis.TryGetValue(name, out string? path)) return null;
		Texture2D? tex = ResourceLoader.Load<Texture2D>(path);
		if (tex == null) return null;
		return new TextureRect
		{
			Texture = tex,
			CustomMinimumSize = new Vector2(size, 0),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
	}
}