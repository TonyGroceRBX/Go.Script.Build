// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using GoScriptBuild.Attributes;
using GoScriptBuild.Datamodel.Data;
using GoScriptBuild.Providers.Datastore;
using System;
using System.Collections.Generic;

namespace GoScriptBuild.Datamodel.Services;

[Static("Datastore"), ExplorerExclude]
[SaveIgnore]
public sealed partial class DatastoreService : Instance
{
	private readonly Dictionary<string, Datastore> datastores = [];

	[ScriptMethod]
	public Datastore GetDatastore(string key)
	{
		if (!Root.Network.IsServer) throw new InvalidOperationException("Datastore can only be accessed by server");
		if (key.Length > 32)
		{
			throw new System.Exception("Datastore key must be 32 characters or less");
		}
		if (!datastores.TryGetValue(key, out Datastore? ds))
		{
			IDatastoreProvider provider;

			if (Root.Network.LocalAccountMode)
			{
				provider = new FileDatastoreProvider(Root.Network.ServerDataDir);
			}
			else if (!string.IsNullOrWhiteSpace(Root.Network.ServerAccountEndpoint))
			{
				provider = new ServerAccountDatastoreProvider();
			}
			else if (Root.Network.IsProd)
			{
				provider = new GSBDatastoreProvider();
			}
			else
			{
				provider = new LocalDatastoreProvider();
			}

			ds = new()
			{
				DatastoreService = this
			};
			ds.Connect(key, provider);
			datastores.Add(key, ds);
		}
		return ds;
	}

	[ScriptMethod]
	public Datastore GetPlayerDatastore(Player player, string key)
	{
		// GSB: a store opened while the player was here stays open for the last save, in Players.PlayerRemoved.
		if (player != null && datastores.TryGetValue($"{player.UserID}-{key}", out Datastore? open)) return open;
		if (player == null || Root.Players.GetPlayerFromPeerID(player.PeerID) != player)
			throw new InvalidOperationException("Player data can only be opened for a connected player.");
		if (key.Length > 20)
			throw new InvalidOperationException("Player datastore key must be 20 characters or less.");
		return GetDatastore($"{player.UserID}-{key}");
	}
}
