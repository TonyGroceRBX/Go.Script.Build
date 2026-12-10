// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GoScriptBuild.Datamodel.Services;

/// <summary>
/// Server-side, disk-persisted local friend relationships and pending requests.
/// Used in local/self-hosted mode where no web API exists.
/// </summary>
public sealed class LocalFriendService
{
	private readonly string _friendsPath;
	private readonly string _requestsPath;
	private readonly HashSet<string> _friends = [];
	private readonly List<(int From, int To)> _requests = [];

	private static string Key(int a, int b) => a < b ? $"{a}:{b}" : $"{b}:{a}";

	public LocalFriendService(string dataDir)
	{
		_friendsPath = Path.Join(dataDir, "friends.txt");
		_requestsPath = Path.Join(dataDir, "friend_requests.txt");
		Load();
	}

	private void Load()
	{
		try
		{
			if (File.Exists(_friendsPath))
			{
				foreach (string line in File.ReadAllLines(_friendsPath))
				{
					string[] p = line.Split('\t');
					if (p.Length >= 2 && int.TryParse(p[0], out int a) && int.TryParse(p[1], out int b))
					{
						_friends.Add(Key(a, b));
					}
				}
			}
			if (File.Exists(_requestsPath))
			{
				foreach (string line in File.ReadAllLines(_requestsPath))
				{
					string[] p = line.Split('\t');
					if (p.Length >= 2 && int.TryParse(p[0], out int from) && int.TryParse(p[1], out int to))
					{
						_requests.Add((from, to));
					}
				}
			}
		}
		catch (Exception)
		{
		}
	}

	private void Save()
	{
		try
		{
			string? dir = Path.GetDirectoryName(_friendsPath);
			if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
			File.WriteAllLines(_friendsPath, _friends.Select(k => k.Replace(':', '\t')));
			File.WriteAllLines(_requestsPath, _requests.Select(r => $"{r.From}\t{r.To}"));
		}
		catch (Exception)
		{
		}
	}

	public bool AreFriends(int a, int b) => _friends.Contains(Key(a, b));

	public List<int> GetFriends(int userID)
	{
		List<int> result = [];
		foreach (string key in _friends)
		{
			string[] p = key.Split(':');
			if (!int.TryParse(p[0], out int a) || !int.TryParse(p[1], out int b)) continue;
			if (a == userID) result.Add(b);
			else if (b == userID) result.Add(a);
		}
		return result;
	}

	/// <summary>Requests waiting for the given user to accept (from -> to==userID).</summary>
	public List<int> GetPendingFor(int userID) => _requests.Where(r => r.To == userID).Select(r => r.From).ToList();

	public bool HasPending(int from, int to) => _requests.Any(r => r.From == from && r.To == to);

	public void SendRequest(int from, int to)
	{
		if (from == to || AreFriends(from, to) || HasPending(from, to)) return;
		_requests.Add((from, to));
		Save();
	}

	public bool AcceptRequest(int from, int to)
	{
		int idx = _requests.FindIndex(r => r.From == from && r.To == to);
		if (idx < 0) return false;
		_requests.RemoveAt(idx);
		_friends.Add(Key(from, to));
		Save();
		return true;
	}

	public void DeclineRequest(int from, int to)
	{
		int idx = _requests.FindIndex(r => r.From == from && r.To == to);
		if (idx >= 0)
		{
			_requests.RemoveAt(idx);
			Save();
		}
	}

	public void RemoveFriend(int a, int b)
	{
		if (_friends.Remove(Key(a, b))) Save();
	}
}