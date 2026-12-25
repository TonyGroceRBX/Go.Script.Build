// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Datamodel.Services;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using GoScriptBuild.Utils.Compression;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static GoScriptBuild.Datamodel.Services.NetworkService;

namespace GoScriptBuild.Networking.Synchronizers;

[Internal]
public sealed partial class NetworkReplicateSync : Instance
{
	private const double RemovedKeepTime = 30;
	internal NetworkService NetService = null!;

	// Queue for pending replicate data (waiting for node to spawn)
	private readonly Dictionary<string, List<NetReplicateData>> _pendingReplicates = [];

	public int InstanceLoadedCount = 1;
	public int InstanceToBeLoadedCount = 0;
	public event Action<int, int>? InstanceLoadedProgress;
	private readonly Dictionary<string, (ulong Seq, double Time)> _removedIDs = [];
	private ulong _recvSeq;
	private double _removedSweep;
	private readonly HashSet<NetReplicateData> _worldReplicateSet = [];
	private readonly Dictionary<NetworkedObject, bool> _pendingSends = [];
	private readonly GoScriptBuild.Net.WorldParts<NetReplicateData[]> _worldParts = new();
	private readonly GoScriptBuild.Net.BuildBudget _worldBudget = new(GoScriptBuild.Net.BuildBudget.Joining); // one for all parts
	private ulong _worldBuildStart;

	private static readonly bool _useNetworkLog = false;

	static NetworkReplicateSync()
	{
		_useNetworkLog = OS.HasFeature("netlog");
	}

	public override void Init()
	{
		SetProcess(true);
		base.Init();
	}

	public void SyncPlaceToPlayer(Player plr)
	{
		World game = NetService.Root;
		NetworkedObject[] netObjs = game.GetReplicateDescendants();

		game.NetSendAllPropUpdate(plr.PeerID);

		_ = SendWorld(netObjs, plr);
	}

	// A part per frame (GSB). Do not go back to one message: packing a big map stops the server for everyone.
	// What changes meanwhile is safe: updates, moves and removals carry numbers, and an object that is not
	// there yet waits for its parent.
	private async Task SendWorld(NetworkedObject[] netObjs, Player plr)
	{
		int peerID = plr.PeerID, parts = 0, packedBytes = 0, sentBytes = 0;
		ulong start = Time.GetTicksMsec();
		double first = 0, longest = 0; // the first part of a server's first join also waits for .NET to compile this code
		try
		{
			List<NetworkedObject> part = [];
			List<NetReplicateData> data = [];
			long partStart = 0;
			await NetService.WorldSending.Send(netObjs.Length, Globals.Singleton.WaitFrame, () => IsDeleted || plr.IsDeleted || NetService.NetInstance == null, i =>
			{
				if (partStart == 0) partStart = System.Diagnostics.Stopwatch.GetTimestamp();
				if (netObjs[i].IsDeleted) return;
				part.Add(netObjs[i]);
				PackNetObj(netObjs[i], data);
			}, last =>
			{
				NetService.TransformSync.SendChunk(part, plr);
				byte[] packed = SerializeUtils.Serialize<NetReplicateData[]>([.. data]);
				byte[] rawData = ZstdCompressionUtils.Compress(packed);
				RpcId(peerID, nameof(NetRecvWorldPart), rawData, netObjs.Length, last);
				part.Clear();
				data.Clear();
				parts++;
				packedBytes += packed.Length;
				sentBytes += rawData.Length;
				double took = partStart == 0 ? 0 : System.Diagnostics.Stopwatch.GetElapsedTime(partStart).TotalMilliseconds;
				partStart = 0;
				if (parts == 1) first = took;
				else longest = Math.Max(longest, took);
				if (last) GSB.Print($"[Server] Sent {netObjs.Length} objects to {plr.Name} in {parts} parts over {Time.GetTicksMsec() - start} ms, first {first:0.0} ms, longest after it {longest:0.0} ms, {packedBytes / 1024} KB to {sentBytes / 1024} KB");
			});
		}
		catch (Exception ex)
		{
			// A world with a hole in it must not look like a finished one
			GSB.PrintErr("[Server] Could not send the world: ", ex);
			if (!IsDeleted && !plr.IsDeleted) NetService.DisconnectPeer(peerID, "The server could not send the world.", DisconnectionCodeEnum.NetInstanceFailure);
		}
	}

	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable)]
	private async void NetRecvWorldPart(byte[] rawBytes, int total, bool last)
	{
		if (_worldBuildStart == 0)
		{
			_worldBuildStart = Time.GetTicksMsec();
			GoScriptBuild.Projects.HiddenWorld.Hide(); // GSB: nothing to see until it is built
		}
		InstanceToBeLoadedCount = Math.Max(total, 1);
		try
		{
			await _worldParts.Add(++_recvSeq, Task.Run(() => SerializeUtils.Deserialize<NetReplicateData[]>(ZstdCompressionUtils.DecompressMessage(rawBytes))!), last, async (seq, data, isLast) =>
			{
				if (IsDeleted) return;
				await BuildChunk(data, seq, true);
				if (!isLast || IsDeleted) return;
				GSB.Print($"[Client] World of {total} objects built in {Time.GetTicksMsec() - _worldBuildStart} ms");
				CheckWorldBuilt(); // the last objects may already be there
			});
		}
		catch (Exception ex)
		{
			GSB.PrintErr("[Client] Could not read the world: ", ex);
			NetService.DisconnectSelf("The world could not be read.", DisconnectionCodeEnum.NetInstanceFailure);
		}
	}

	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable)]
	private async void NetRecvChunk(byte[] rawBytes)
	{
		_recvSeq++;
		ulong seq = _recvSeq;
		// Unpacked on another thread: a big map is tens of megabytes, and the window must keep answering.
		// The order is safe: _recvSeq was taken above, so removals that arrive meanwhile count as newer.
		NetReplicateData[] netObjsData = await Task.Run(() => SerializeUtils.Deserialize<NetReplicateData[]>(ZstdCompressionUtils.DecompressMessage(rawBytes))!);
		if (IsDeleted) return;
		await BuildChunk(netObjsData, seq, false);
	}

	private async Task BuildChunk(NetReplicateData[] netObjsData, ulong seq, bool isPlaceReplicate)
	{
		foreach (NetReplicateData data in netObjsData)
		{
			if (_removedIDs.TryGetValue(data.NetworkID, out var removed) && removed.Seq < seq) _removedIDs.Remove(data.NetworkID);
		}

		// Wait frame for all deletion to finish
		// (not for parts of the arriving world: IDs are never used twice, and a frame for each part adds up)
		if (!isPlaceReplicate)
		{
			await Globals.Singleton.WaitFrame();
			await Globals.Singleton.WaitFrame();
			if (IsDeleted) return;
		}

		foreach (NetReplicateData data in netObjsData)
		{
			// If already exists, continue
			if (Root.NetworkObjects.ContainsKey(data.NetworkID)) continue;
			if (isPlaceReplicate)
			{
				_worldReplicateSet.Add(data);
			}
		}

		GoScriptBuild.Net.BuildBudget budget = isPlaceReplicate ? _worldBudget : new(GoScriptBuild.Net.BuildBudget.Playing);
		foreach (NetReplicateData data in netObjsData)
		{
			if (budget.Spent)
			{
				await Globals.Singleton.WaitFrame();
				if (IsDeleted) return;
				budget.NextFrame();
			}

			if (_useNetworkLog) { GSB.Print($"[Net] [{NetService.LocalPeerID}] on the way {data.Name}"); }

			if (data.ParentNodeID == null)
			{
				if (_useNetworkLog) { GSB.Print($"[Net] [{NetService.LocalPeerID}] {data.Name} no parent"); }
				CountInstanceLoaded(null);
				continue;
			}

			string parentID = data.ParentNodeID;
			string parentPath = data.ParentNodePath;
			NetworkedObject? parentNode = NetService.Root.GetNetObjectFromID(parentID);

			// Fallback to path;
			parentNode ??= NetService.Root.GetNetObj(parentPath);

			if (IsRemovedAfter(data.NetworkID, seq) || IsRemovedAfter(parentID, seq))
			{
				if (_useNetworkLog) { GSB.Print($"[Net] [{NetService.LocalPeerID}] {data.Name} removed"); }
				if (!IsRemovedAfter(data.NetworkID, seq)) _removedIDs[data.NetworkID] = _removedIDs[parentID];
				if (isPlaceReplicate && _worldReplicateSet.Remove(data)) CountInstanceLoaded(null);
				continue;
			}

			if (parentNode != null)
			{
				if (_useNetworkLog) { GSB.Print($"[Net] [{NetService.LocalPeerID}] Chunk Replicate {data.Name}"); }
				parentNode?.RecvReplicate(data);
			}
			else
			{
				List<NetReplicateData> value = GetPendingReplicates(parentID);
				if (_useNetworkLog) { GSB.Print($"[Net] [{NetService.LocalPeerID}] Pending {data.Name}"); }
				value.Add(data);
			}
		}
	}

	// Fallsafe for pending replicates
	public override void Process(double delta)
	{
		base.Process(delta);

		// Debugging magic key
		if (Input.IsActionJustPressed("magic"))
		{
			foreach (var item in _worldReplicateSet)
			{
				GSB.Print(item.Name, " netID: ", item.NetworkID);
			}
		}

		// Check for pending replications
		if (_pendingReplicates.Count == 0)
		{
			SetProcess(false);
			return;
		}

		foreach (string key in _pendingReplicates.Keys.ToArray())
		{
			NetworkedObject? node = NetService.Root.GetNetObjectFromID(key);
			if (node != null)
			{
				CheckLeftoverReplication(node);
			}
		}

		if (_pendingReplicates.Count == 0)
		{
			SetProcess(false);
		}
	}

	public void BroadcastChunk(NetworkedObject[] netObjs)
	{
		if (NetService.NetworkMode != NetworkModeEnum.Client) return;
		NetService.TransformSync.BroadcastChunk(netObjs);
		byte[] rawData = ZstdCompressionUtils.Compress(SerializeUtils.Serialize(PackNetObjs(netObjs)));

		//GD.PushWarning("Broadcast chunk ", netObjs.Length);

		Rpc(nameof(NetRecvChunk), rawData);
	}

	public static void MarkChunkOverride(NetworkedObject[] netObjs)
	{
		foreach (NetworkedObject item in netObjs)
		{
			item.ChunkBroadcastOverride = true;
		}
	}

	private static NetReplicateData[] PackNetObjs(IReadOnlyList<NetworkedObject> netObjs)
	{
		List<NetReplicateData> netObjsData = new(netObjs.Count);
		foreach (NetworkedObject netObj in netObjs) PackNetObj(netObj, netObjsData);
		return [.. netObjsData];
	}

	private static void PackNetObj(NetworkedObject netObj, List<NetReplicateData> netObjsData)
	{
		// If no sync, skip
		if (netObj.GetType().IsDefinedCached(typeof(NoSyncAttribute), false)) return;

		if (!netObj.ShouldReplicate) return;

		NetReplicateData data = netObj.GetNetReplicateData();
		data.IsSyncOnce = true;
		netObjsData.Add(data);
		if (_useNetworkLog) { GSB.Print($"[Net] Packing {netObj.Name}"); }
	}

	private void CheckLeftoverReplication(NetworkedObject node)
	{
		string netID = node.NetworkedObjectID;

		if (_pendingReplicates.TryGetValue(netID, out List<NetReplicateData>? list))
		{
			foreach (NetReplicateData data in list)
			{
				node.RecvReplicate(data);
			}
			_pendingReplicates.Remove(netID);
		}
	}

	private List<NetReplicateData> GetPendingReplicates(string parentID)
	{
		if (!_pendingReplicates.TryGetValue(parentID, out List<NetReplicateData>? value))
		{
			value = [];
			_pendingReplicates[parentID] = value;
		}

		SetProcess(true);
		return value;
	}

	internal void CountInstanceLoaded(NetworkedObject? obj)
	{
		if (obj != null)
		{
			// If object is not from world replicate, return
			if (!_worldReplicateSet.Remove(new() { NetworkID = obj.NetworkedObjectID })) return;
		}
		InstanceLoadedCount += 1;
		if (InstanceToBeLoadedCount != 0 && !NetService.IsPlaceReplicationDone)
		{
			InstanceLoadedProgress?.Invoke(Math.Min(InstanceLoadedCount, InstanceToBeLoadedCount), InstanceToBeLoadedCount);
			CheckWorldBuilt();
		}
	}

	private void CheckWorldBuilt()
	{
		if (_worldParts.AllHere && _worldReplicateSet.Count == 0) NetService.NetWorldSyncd();
	}

	public void SendNetReplicate(NetworkedObject netObj, bool isSyncOnce = false)
	{
		// if not client, return
		if (NetService.NetworkMode != NetworkModeEnum.Client) return;

		// don't sync if not ready
		if (!netObj.Root.IsLoaded) return;

		// If should not replicate, return
		if (netObj.IsDeleted || !netObj.ShouldReplicate) return;

		if (_useNetworkLog) { GSB.Print($"[Net] Send Replicate {netObj.Name}"); }

		if (_pendingSends.Count == 0)
		{
			Callable.From(FlushNetReplicates).CallDeferred();
		}

		_pendingSends[netObj] = isSyncOnce || _pendingSends.GetValueOrDefault(netObj);
	}

	private void FlushNetReplicates()
	{
		if (_pendingSends.Count == 0) return;

		List<NetReplicateData> data = new(_pendingSends.Count);

		foreach ((NetworkedObject netObj, bool isSyncOnce) in _pendingSends)
		{
			if (netObj.IsDeleted || !netObj.ShouldReplicate) continue;

			NetReplicateData netdata = netObj.GetNetReplicateData();
			netdata.IsSyncOnce = isSyncOnce;

			if (netObj is Dynamic dyn)
			{
				netdata.Transform = NetService.TransformSync.GetReplicateTransform(dyn);
			}

			data.Add(netdata);
		}

		_pendingSends.Clear();

		if (data.Count == 0) return;

		Rpc(nameof(NetRecvReplicate), ZstdCompressionUtils.Compress(SerializeUtils.Serialize<NetReplicateData[]>([.. data])));
	}

	public void SendNetReplicateRemove(NetworkedObject netobj, long peerID = -1)
	{
		FlushNetReplicates();

		if (peerID != -1)
		{
			RpcId((int)peerID, nameof(NetRecvReplicateRemove), netobj.NetworkedObjectID);
		}
		else
		{
			Rpc(nameof(NetRecvReplicateRemove), netobj.NetworkedObjectID);
		}
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable)]
	private async void NetRecvReplicate(byte[] rawBytes)
	{
		// Ignore if from server itself
		if (NetService.IsServer) return;
		_recvSeq++;
		ulong seq = _recvSeq;

		NetReplicateData[] netObjsData = SerializeUtils.Deserialize<NetReplicateData[]>(ZstdCompressionUtils.DecompressMessage(rawBytes))!;

		foreach (NetReplicateData data in netObjsData)
		{
			if (_removedIDs.TryGetValue(data.NetworkID, out var removed) && removed.Seq < seq) _removedIDs.Remove(data.NetworkID);
			if (data.Transform != null && NetService.Root.GetNetObjectFromID(data.NetworkID) == null)
			{
				NetService.TransformSync.RecvReplicateTransform(data.NetworkID, data.Transform, RemoteSenderId);
			}
		}

		await Globals.Singleton.WaitFrame();

		foreach (NetReplicateData data in netObjsData)
		{
			if (IsRemovedAfter(data.NetworkID, seq) || IsRemovedAfter(data.ParentNodeID, seq))
			{
				NetService.TransformSync.DropPendingTransform(data.NetworkID);
				continue;
			}
			try
			{
				RecvNetReplicate(data);
			}
			catch (Exception ex)
			{
				GSB.PrintErr($"[Net] Failed to replicate {data.Name}: {ex}");
			}
			if (data.Transform != null && NetService.Root.GetNetObjectFromID(data.NetworkID) != null)
			{
				NetService.TransformSync.RecvReplicateTransform(data.NetworkID, data.Transform, RemoteSenderId);
			}
		}
	}

	internal bool IsRemoved(string netID)
	{
		return _removedIDs.ContainsKey(netID);
	}

	private bool IsRemovedAfter(string? netID, ulong seq)
	{
		return netID != null && _removedIDs.TryGetValue(netID, out var removed) && removed.Seq > seq;
	}

	private void MarkRemoved(string netID, ulong seq)
	{
		double now = World.LocalClock;
		// Not while the map is arriving: an object of it can be built long after it was removed
		if (now - _removedSweep > 1 && NetService.IsPlaceReplicationDone)
		{
			_removedSweep = now;
			foreach (var (id, removed) in _removedIDs.ToArray())
			{
				if (now - removed.Time > RemovedKeepTime) _removedIDs.Remove(id);
			}
		}
		_removedIDs[netID] = (seq, now);
		NetService.TransformSync.DropPendingTransform(netID);
		// Removed while it waited for its parent: it will never be built, so joining must not wait for it
		if (_worldReplicateSet.Remove(new() { NetworkID = netID })) CountInstanceLoaded(null);
		if (_pendingReplicates.Remove(netID, out List<NetReplicateData>? children))
		{
			foreach (NetReplicateData child in children)
			{
				MarkRemoved(child.NetworkID, seq);
			}
		}
		foreach (List<NetReplicateData> list in _pendingReplicates.Values)
		{
			list.RemoveAll(d => d.NetworkID == netID);
		}
	}

	private void RecvNetReplicate(NetReplicateData replicateData)
	{
		string parentID = replicateData.ParentNodeID;
		string parentNodePath = replicateData.ParentNodePath;

		if (_useNetworkLog) { GSB.Print($"[Net] Recv Replicate {replicateData.Name}"); }

		NetworkedObject? parent = NetService.Root.GetNetObjectFromID(parentID);

		// Fallback to path
		parent ??= NetService.Root.GetNetObj(parentNodePath);

		if (parent != null)
		{
			NetworkedObject? existingChild = NetService.Root.GetNetObjectFromID(replicateData.NetworkID);

			if (existingChild != null)
			{
				NetworkedObject? currentParent = existingChild.NetworkParent;

				if (currentParent != parent)
				{
					if (parent != existingChild)
					{
						if (_useNetworkLog) { GSB.Print($"[Net] [@] Reparent {replicateData.Name}"); }

						existingChild.NetworkParent = parent;
					}
				}
			}
			else
			{
				if (_useNetworkLog) { GSB.Print($"[Net] [+] Add {replicateData.Name}"); }
				parent.RecvReplicate(replicateData);
			}
		}
		else
		{
			// Parent not ready yet → queue
			List<NetReplicateData> value = GetPendingReplicates(parentID);
			if (_useNetworkLog) { GSB.Print($"[Net] [?] Pending {replicateData.Name}"); }
			value.Add(replicateData);
		}
	}

	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable)]
	private async void NetRecvReplicateRemove(string nodePath)
	{
		if (NetService.IsServer) return;
		_recvSeq++;
		ulong seq = _recvSeq;
		MarkRemoved(nodePath, seq);

		await Globals.Singleton.WaitFrame();

		NetworkedObject? targetObj = NetService.Root.GetNetObjectFromID(nodePath);

		// If target still exists, remove
		if (targetObj != null)
		{
			if (_useNetworkLog) { GSB.Print($"[Net] [-] Remove {targetObj.NetworkPath}"); }
			if (targetObj is Instance instance)
			{
				foreach (Instance child in instance.GetDescendants())
				{
					if (child.NetworkedObjectID != "") MarkRemoved(child.NetworkedObjectID, seq);
				}
			}
			targetObj.ForceDelete();
		}
		else
		{
			if (_useNetworkLog) { GSB.Print($"[Net] [-] [?] Net Obj doesn't exist {nodePath}"); }
		}
	}

	// Flush pending replicates
	public void FlushPendingReplicates(NetworkedObject netObj)
	{
		string netID = netObj.NetworkedObjectID;
		if (_pendingReplicates.TryGetValue(netID, out List<NetReplicateData>? queued))
		{
			_pendingReplicates.Remove(netID);
			if (_useNetworkLog) { GSB.Print($"[Net] [{NetService.LocalPeerID}] Resolve Pending {netID}"); }
			foreach (NetReplicateData r in queued)
			{
				if (_useNetworkLog) { GSB.Print($"[Net] [{NetService.LocalPeerID}] {netID} Resolve Pending Replicate {r.Name}"); }

				netObj.RecvReplicate(r);
			}
		}
	}

	public override void PreDelete()
	{
		SetProcess(false);
		_pendingSends.Clear();
		_pendingReplicates.Clear();
		_removedIDs.Clear();
		_worldReplicateSet.Clear();
		_worldParts.Clear();
		InstanceLoadedProgress = null;
		base.PreDelete();
	}
}
