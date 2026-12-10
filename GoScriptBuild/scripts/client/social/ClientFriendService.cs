// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;

namespace GoScriptBuild.Client.Social;

/// <summary>
/// Client-side view of local friend relationships, populated by the server.
/// </summary>
public static class ClientFriendService
{
	public static readonly HashSet<int> Friends = [];
	public static readonly Dictionary<int, string> Pending = [];

	public static event Action? Changed;

	public static void NotifyChanged() => Changed?.Invoke();

	public static bool IsFriend(int userID) => Friends.Contains(userID);
	public static bool HasPendingFrom(int userID) => Pending.ContainsKey(userID);

	public static void ApplyServerList(IReadOnlyList<int> friends, IReadOnlyList<int> pending, Func<int, string> nameResolver)
	{
		Friends.Clear();
		foreach (int id in friends) Friends.Add(id);
		Pending.Clear();
		foreach (int id in pending) Pending[id] = nameResolver(id);
		Changed?.Invoke();
	}

	public static void Clear()
	{
		Friends.Clear();
		Pending.Clear();
		Changed?.Invoke();
	}
}