// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Client.Networking;
using GoScriptBuild.Shared;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace GoScriptBuild.Networking;

/// <summary>
/// ENet network instance
/// </summary>
public class NetworkInstance
{
	private const float SilenceTimeoutSeconds = 5.0f;
	private const int DataChannelAuthTimeoutMs = 10000;
	private const ENetConnection.CompressionMode CompressionMode = ENetConnection.CompressionMode.RangeCoder;
	private const int BandwidthInLimit = 0;
	internal const int BandwidthOutLimit = 48 * 1024;
	private const int BandwidthPerPlayer = 200 * 1024; // 200 KB/s per player
	private long _lastMessageTicks = DateTime.UtcNow.Ticks;
	private readonly Dictionary<int, string> _dataServerTokens = [];

	private const int PacketThrottleInterval = 5000;
	private const int PacketThrottleAcceleration = 2;

	private const int DefaultCapacity = 67;
	private const int DefaultPort = 21441;
	private const int ChannelCount = 5;
	private const int PollIntervalMs = 5;
	private const int MaxActionsPerPoll = 256;
	private const int MaxInboundEventsBeforeActions = 256;
	private const int MaxInboundPacketsBeforeActions = 256;

	private readonly ENetConnection _peer;

	private readonly ConcurrentQueue<PendingNetworkAction> _actionQueue = new();
	internal readonly ConcurrentDictionary<int, ENetPacketPeer> IdToPeer = [];
	internal readonly ConcurrentDictionary<ENetPacketPeer, int> PeerToId = [];
	internal readonly ConcurrentDictionary<int, double> PeerRoundTrips = [];
	internal readonly ConcurrentDictionary<int, int> PeerPings = [];
	private const int RoundTripIntervalMs = 100;
	private long _lastRoundTripUpdate;

	private readonly ConcurrentQueue<DeferredNetworkEvent> _mainThreadEventQueue = new();
	private int _mainThreadDrainScheduled = 0;
	private Task? _networkTask;

	public ICollection<int> PeerIds => IdToPeer.Keys;
	private int _peerCounter = 1;
	internal readonly GoScriptBuild.Net.ConnectionGuard Guard = new(); // GSB: limits per connected computer
	private GoScriptBuild.Net.SecureLink? _link; // GSB: encryption, on the joining side
	private bool _connected, _ended;
	private Func<bool>? _connect;

	public event Action<int>? PeerConnected;
	public event Action<int>? PeerDisconnected;
	public event Action? ClientConnected;
	public event Action? ClientDisconnected;
	public event Action<NetInstanceErrorEnum>? ClientError;
	public event MessageReceivedHandler? MessageReceived;
	public double LastReceiveTime { get; private set; }

	public bool IsSilence { get; private set; } = false;
	internal int ProcessedMessages { get; private set; }
	public bool IsServer { get; private set; } = false;
	private volatile bool _shutdownd = false;

	public NetworkInstance()
	{
		_peer = new();
	}

	public void CreateServer(int port = DefaultPort)
	{
		Error e = _peer.CreateHostBound("*", port, DefaultCapacity, ChannelCount);
		_peer.Compress(CompressionMode);

		if (e != Error.Ok)
		{
			GSB.PrintErr("Couldn't create host: ", e);
		}
		else
		{
			GoScriptBuild.Net.SecureLink.Serve(_peer); // GSB: encrypted
		}

		IsServer = true;

		PostPeerCreate();
	}

	public async Task CreateClient(string address, int port, bool checkIdentity = true, string? certificate = null)
	{
		_link = new(address, port, checkIdentity, certificate); // GSB: encrypted
		_connect = () => StartConnecting(address, port);
		if (_connect()) PostPeerCreate();
	}

	private bool StartConnecting(string address, int port)
	{
		Error e = _peer.CreateHost(DefaultCapacity, ChannelCount);
		_peer.BandwidthLimit(BandwidthInLimit, BandwidthOutLimit);
		_peer.Compress(CompressionMode);

		if (e != Error.Ok)
		{
			GSB.PrintErr("Couldn't create host: ", e);
			return false;
		}

		_link!.Secure(_peer);
		_peer.ConnectToHost(address, port, ChannelCount, GoScriptBuild.Net.SecureLink.Version);
		return true;
	}

	/// <summary>While connecting: tries again when it is time to. False when there is nothing left to do on this pass.</summary>
	private bool KeepConnecting()
	{
		if (_ended) return false;
		NetInstanceErrorEnum? over = _link!.SomeoneElseAnswers() ? NetInstanceErrorEnum.OtherServer : null;
		GoScriptBuild.Net.SecureLink.Next next = _link.WhatNow();
		if (over == null && next == GoScriptBuild.Net.SecureLink.Next.GiveUp) over = NetInstanceErrorEnum.NoAnswer;
		if (over is { } reason)
		{
			_ended = true;
			EnqueueEvent(DeferredNetworkEvent.ClientError(reason));
			return false;
		}
		if (next == GoScriptBuild.Net.SecureLink.Next.TryAgain)
		{
			_peer.Destroy();
			_connect!();
		}
		return true;
	}

	/// <summary>
	/// Adapt server bandwidth to player count
	/// </summary>
	/// <param name="_">used to be player count</param>
	public void AdaptBandwidth(int _)
	{
		// TODO: TEMP FIX, unlimit out bandwidth
		_peer.BandwidthLimit(0, 0);
	}

	private void PostPeerCreate()
	{
		_networkTask = Task.Run(NetworkLoop);
	}

	internal bool VerifyDataServerToken(int peerID, string token)
	{
		if (_dataServerTokens.TryGetValue(peerID, out var val))
		{
			if (val == token)
			{
				// DataServer Token success, remove the token too
				_dataServerTokens.Remove(peerID);
				return true;
			}
		}
		return false;
	}

	public ENetPacketPeer? GetPacketPeerFromId(int id)
	{
		if (IdToPeer.TryGetValue(id, out ENetPacketPeer? p))
		{
			return p;
		}
		return null;
	}

	public void SendMessage(int targetID, byte[] data, TransferMode transferMode, int transferChannel = 0)
	{
		if (_shutdownd) return;
		_actionQueue.Enqueue(PendingNetworkAction.Send(targetID, data, transferMode, transferChannel));
	}

	public void DisconnectPeer(int targetID, bool force = false)
	{
		if (_shutdownd) return;
		_actionQueue.Enqueue(PendingNetworkAction.Disconnect(targetID, force));
	}

	public void Shutdown()
	{
		if (_shutdownd) return;
		_shutdownd = true;
		try
		{
			_networkTask?.Wait(1000);
		}
		catch (AggregateException ex)
		{
			GD.PushError("Network loop shutdown error: ", ex.Flatten());
		}

		try
		{
			foreach ((_, ENetPacketPeer pk) in IdToPeer)
			{
				if (GodotObject.IsInstanceValid(pk)) pk.PeerDisconnect();
			}
			_link?.Close();
			if (GodotObject.IsInstanceValid(_peer))
			{
				_peer.Flush();
				_peer.Destroy();
			}
		}
		finally
		{
			ClearQueue(_actionQueue);
			ClearQueue(_mainThreadEventQueue);
			IdToPeer.Clear();
			PeerToId.Clear();
			_dataServerTokens.Clear();
			PeerConnected = null;
			PeerDisconnected = null;
			ClientConnected = null;
			ClientDisconnected = null;
			ClientError = null;
			MessageReceived = null;
		}
	}

	public void BroadcastMessage(byte[] data, TransferMode transferMode, int transferChannel = 0, int[]? except = null)
	{
		if (_shutdownd) return;
		_actionQueue.Enqueue(PendingNetworkAction.Broadcast(data, transferMode, transferChannel, except));
	}

	internal void BroadcastMessageExcept(byte[] data, TransferMode transferMode, int transferChannel, int except)
	{
		if (_shutdownd) return;
		_actionQueue.Enqueue(PendingNetworkAction.BroadcastExcept(data, transferMode, transferChannel, except));
	}

	private void NetworkLoop()
	{
		while (true)
		{
			if (_shutdownd) return;
			if (!GodotObject.IsInstanceValid(_peer)) return;
			try
			{
				ProcessNetwork();
				UpdateRoundTrips();
				ProcessActionQueue();
				CheckSilence();
			}
			catch (Exception ex)
			{
				GD.PushError(ex);
			}
			if (_actionQueue.IsEmpty)
			{
				Thread.Sleep(PollIntervalMs);
			}
		}
	}

	public double PopStatistic(ENetConnection.HostStatistic hs)
	{
		if (_shutdownd || !GodotObject.IsInstanceValid(_peer)) return 0;
		return _peer.PopStatistic(hs);
	}

	private void ProcessNetwork()
	{
		int processedEvents = 0;
		int processedPackets = 0;
		if (_link != null && !_connected && !KeepConnecting()) return;
		Godot.Collections.Array serviceData = _peer.Service();
		while (true)
		{
			ENetConnection.EventType eventType = (ENetConnection.EventType)(int)serviceData[0];
			if (eventType == ENetConnection.EventType.None)
				break;
			ENetPacketPeer? fromPeer = (ENetPacketPeer?)serviceData[1];
			int peerID = 0;
			if (fromPeer != null)
			{
				if (PeerToId.TryGetValue(fromPeer, out int p))
				{
					peerID = p;
				}
			}

			if (eventType == ENetConnection.EventType.Connect)
			{
				if (fromPeer == null) { GSB.PrintWarn("Connect received but peer is null, return"); return; }

				if (!IsServer)
				{
					peerID = 1;
					_connected = true;
					_link?.Close();
				}
				else
				{
					// GSB: turned away before it gets a number, so nothing it sends is ever read
					int no = (int)serviceData[2] != GoScriptBuild.Net.SecureLink.Version ? GoScriptBuild.Net.SecureLink.OtherVersion
						: !Guard.Connected(_peerCounter + 1, fromPeer.GetRemoteAddress()) ? GoScriptBuild.Net.SecureLink.TooManyWaiting : 0;
					if (no != 0)
					{
						fromPeer.PeerDisconnect(no);
						serviceData = _peer.Service(0);
						continue;
					}
					_peerCounter++;
					peerID = _peerCounter;
				}

				IdToPeer[peerID] = fromPeer;
				PeerToId[fromPeer] = peerID;
				fromPeer.ThrottleConfigure(PacketThrottleInterval, PacketThrottleAcceleration, 0);
				fromPeer.SetTimeout(32, 15000, 30000);

				if (IsServer)
				{
					EnqueueEvent(DeferredNetworkEvent.PeerConnected(peerID));
				}
				else
				{
					EnqueueEvent(DeferredNetworkEvent.ClientConnected());
				}
			}
			else if (eventType == ENetConnection.EventType.Disconnect)
			{
				if (fromPeer == null) { GSB.PrintWarn("Disconnect received but peer is null, return"); return; }
				if (!IsServer && Reason((int)serviceData[2]) is { } reason) EnqueueEvent(DeferredNetworkEvent.ClientError(reason));
				else if (!IsServer || peerID != 0) HandlePeerDisconnected(peerID, fromPeer); // 0: one that was turned away
			}
			else if (eventType == ENetConnection.EventType.Receive)
			{
				Interlocked.Exchange(ref _lastMessageTicks, DateTime.UtcNow.Ticks);
				if (fromPeer == null) { GSB.PrintWarn("Message received but peer is null, return"); return; }
				while (fromPeer.GetAvailablePacketCount() > 0)
				{
					int pkf = fromPeer.GetPacketFlags();
					TransferMode m = pkf switch
					{
						(int)ENetPacketPeer.FlagReliable => TransferMode.Reliable,
						(int)ENetPacketPeer.FlagUnreliableFragment => TransferMode.UnreliableOrdered,
						(int)ENetPacketPeer.FlagUnsequenced => TransferMode.Unreliable,
						_ => TransferMode.Unreliable,
					};
					byte[] data = fromPeer.GetPacket();
					if (IsServer)
					{
						var verdict = Guard.Message(peerID, data.Length, m == TransferMode.Reliable, Time.GetTicksUsec() / 1e6);
						if (verdict == GoScriptBuild.Net.ConnectionGuard.Verdict.Close)
						{
							GSB.PrintWarn($"Closed the connection of peer {peerID}: too many messages.");
							LetGo(peerID, fromPeer, GoScriptBuild.Net.SecureLink.TooManyMessages);
							break;
						}
						if (verdict == GoScriptBuild.Net.ConnectionGuard.Verdict.Drop) continue;
					}

					EnqueueEvent(DeferredNetworkEvent.MessageReceived(peerID, data, m));
					processedPackets++;
					if (processedPackets >= MaxInboundPacketsBeforeActions)
					{
						ProcessActionQueue();
						processedPackets = 0;
					}
				}
			}
			else if (eventType == ENetConnection.EventType.Error)
			{
				if (_link != null && !_connected)
				{
					// GSB: no server there yet, or not the one this player knows. KeepConnecting tries again.
					_link.Refused();
					return;
				}
				if (_link != null)
				{
					// GSB: the server closed the encrypted connection, or is gone
					if (_ended) return;
					_ended = true;
					EnqueueEvent(DeferredNetworkEvent.ClientDisconnected());
					return;
				}
				GSB.PrintErr("Client error");
				EnqueueEvent(DeferredNetworkEvent.ClientError(NetInstanceErrorEnum.NetworkError));
				return; // asking again at once would only repeat it
			}
			else if (eventType == ENetConnection.EventType.None) return;

			processedEvents++;
			if (processedEvents >= MaxInboundEventsBeforeActions)
			{
				ProcessActionQueue();
				processedEvents = 0;
			}

			serviceData = _peer.Service(0);
		}
	}

	/// <summary>Why the connection ended, when there is more to say than "disconnected".</summary>
	private NetInstanceErrorEnum? Reason(int number) => number switch
	{
		GoScriptBuild.Net.SecureLink.OtherVersion => NetInstanceErrorEnum.OtherVersion,
		GoScriptBuild.Net.SecureLink.TooManyMessages => NetInstanceErrorEnum.TooManyMessages,
		GoScriptBuild.Net.SecureLink.TooManyWaiting => NetInstanceErrorEnum.TooManyWaiting,
		_ => _connected ? null : NetInstanceErrorEnum.NoAnswer
	};

	private void CheckSilence()
	{
		// Only check silence in client
		if (IsServer) return;

		long lastTicks = Interlocked.Read(ref _lastMessageTicks);
		double elapsedSeconds = TimeSpan.FromTicks(DateTime.UtcNow.Ticks - lastTicks).TotalSeconds;

		bool currentlySilent = elapsedSeconds > SilenceTimeoutSeconds;

		if (currentlySilent != IsSilence)
		{
			IsSilence = currentlySilent;
			if (IsSilence)
			{
				GSB.PrintErr("[!] Network connection has gone silent");
			}
			else
			{
				GSB.Print("[i] Network connection resumed.");
			}
		}
	}

	private void ProcessActionQueue()
	{
		for (int processed = 0; processed < MaxActionsPerPoll && _actionQueue.TryDequeue(out PendingNetworkAction action); processed++)
		{
			try
			{
				if (action.Kind == NetworkActionKind.Broadcast)
				{
					foreach ((int id, ENetPacketPeer broadcastPeer) in IdToPeer)
					{
						bool isExcluded = id == action.ExceptPeer ||
							action.ExceptPeers is not null && Array.IndexOf(action.ExceptPeers, id) >= 0;
						if (isExcluded || !broadcastPeer.IsActive()) continue;
						broadcastPeer.Send(action.TransferChannel, action.Data!, (int)action.TransferMode);
					}
					continue;
				}

				ENetPacketPeer? peer = GetPacketPeerFromId(action.TargetID);
				if (peer == null)
				{
					GD.PushWarning(action.TargetID, " doesn't exist");
					continue;
				}

				if (action.Kind == NetworkActionKind.Send)
				{
					Error err = peer.Send(action.TransferChannel, action.Data!, (int)action.TransferMode);
					if (err != Error.Ok)
					{
						GD.PushError("Send error: ", err);
					}
				}
				else if (action.Force)
				{
					LetGo(action.TargetID, peer, 0);
				}
				else
				{
					peer.PeerDisconnect();
				}
			}
			catch (Exception ex)
			{
				GD.PushError("Error processing queued action: ", ex);
			}
		}
	}

	private void UpdateRoundTrips()
	{
		long now = System.Environment.TickCount64;
		if (now - _lastRoundTripUpdate < RoundTripIntervalMs) return;
		_lastRoundTripUpdate = now;
		foreach ((int id, ENetPacketPeer peer) in IdToPeer)
		{
			double roundTrip = peer.GetStatistic(ENetPacketPeer.PeerStatistic.RoundTripTime);
			double variance = peer.GetStatistic(ENetPacketPeer.PeerStatistic.RoundTripTimeVariance);
			PeerRoundTrips[id] = (roundTrip + 4 * variance) / 1000;
			PeerPings[id] = Mathf.RoundToInt(roundTrip);
		}
	}

	/// <summary>
	/// Ends a connection from this side. From here on nothing it sends is read.
	/// Do-Not-Break: never PeerDisconnectNow or Reset here. The engine (4.7, ENetConnection::service) then goes on
	/// using the list entry it has just deleted, which crashes the server at random; kicking a player did that.
	/// </summary>
	private void LetGo(int peerID, ENetPacketPeer peer, int reason)
	{
		peer.SetTimeout(4, 1000, 3000); // one that does not answer is not waited for
		peer.PeerDisconnect(reason);
		HandlePeerDisconnected(peerID, peer);
	}

	private void HandlePeerDisconnected(int peerID, ENetPacketPeer peer)
	{
		IdToPeer.TryRemove(peerID, out _);
		PeerRoundTrips.TryRemove(peerID, out _);
		PeerPings.TryRemove(peerID, out _);
		PeerToId.TryRemove(peer, out _);
		Guard.Disconnected(peerID);
		if (IsServer)
		{
			EnqueueEvent(DeferredNetworkEvent.PeerDisconnected(peerID));
		}
		else
		{
			EnqueueEvent(DeferredNetworkEvent.ClientDisconnected());
		}
	}

	private void EnqueueEvent(DeferredNetworkEvent e)
	{
		if (_shutdownd) return;
		_mainThreadEventQueue.Enqueue(e);
		if (Interlocked.CompareExchange(ref _mainThreadDrainScheduled, 1, 0) == 0)
		{
			Callable.From(DrainEvents).CallDeferred();
		}
	}

	private void DrainEvents()
	{
		try
		{
			if (_shutdownd)
			{
				ClearQueue(_mainThreadEventQueue);
				return;
			}

			int pending = _mainThreadEventQueue.Count;
			for (int i = 0; i < pending; i++)
			{
				if (!_mainThreadEventQueue.TryDequeue(out DeferredNetworkEvent e)) break;

				switch (e)
				{
					case { Kind: DeferredNetworkEventKind.PeerConnected }:
						string dataToken = Guid.NewGuid().ToString() + Guid.NewGuid().ToString();
						_dataServerTokens[e.PeerID] = dataToken;
						PeerConnected?.Invoke(e.PeerID);
						break;
					case { Kind: DeferredNetworkEventKind.PeerDisconnected }:
						_dataServerTokens.Remove(e.PeerID);
						PeerDisconnected?.Invoke(e.PeerID);
						break;
					case { Kind: DeferredNetworkEventKind.ClientConnected }:
						ClientConnected?.Invoke();
						break;
					case { Kind: DeferredNetworkEventKind.ClientDisconnected }:
						ClientDisconnected?.Invoke();
						break;
					case { Kind: DeferredNetworkEventKind.ClientError }:
						ClientError?.Invoke(e.Error);
						break;
					case { Kind: DeferredNetworkEventKind.MessageReceived }:
						ProcessedMessages++;
						LastReceiveTime = e.ReceiveTime;
						MessageReceived?.Invoke(e.PeerID, e.Data!, e.TransferMode);
						break;
				}
			}
		}
		finally
		{
			Interlocked.Exchange(ref _mainThreadDrainScheduled, 0);

			if (!_shutdownd && !_mainThreadEventQueue.IsEmpty && Interlocked.CompareExchange(ref _mainThreadDrainScheduled, 1, 0) == 0)
			{
				if (Engine.GetMainLoop() is SceneTree tree)
				{
					tree.Connect(SceneTree.SignalName.ProcessFrame, Callable.From(DrainEvents), (uint)GodotObject.ConnectFlags.OneShot);
				}
				else
				{
					Callable.From(DrainEvents).CallDeferred();
				}
			}
		}
	}

	private static void ClearQueue<T>(ConcurrentQueue<T> queue)
	{
		while (queue.TryDequeue(out _)) { }
	}

	public bool IsPeerConnected(int peerID)
	{
		return IdToPeer.ContainsKey(peerID);
	}

	public delegate void MessageReceivedHandler(int peerID, byte[] data, TransferMode transferMode);

	public enum NetInstanceErrorEnum
	{
		DataChannelConnectFailure,
		DataChannelAuthFailure,
		NetworkError,
		NoAnswer,
		OtherServer,
		OtherVersion,
		TooManyMessages,
		TooManyWaiting
	}

	private enum NetworkActionKind : byte
	{
		Send,
		Broadcast,
		Disconnect
	}

	private readonly struct PendingNetworkAction
	{
		public NetworkActionKind Kind { get; init; }
		public int TargetID { get; init; }
		public byte[]? Data { get; init; }
		public TransferMode TransferMode { get; init; }
		public int TransferChannel { get; init; }
		public int ExceptPeer { get; init; }
		public int[]? ExceptPeers { get; init; }
		public bool Force { get; init; }

		public static PendingNetworkAction Send(int targetID, byte[] data, TransferMode mode, int channel) => new()
		{
			Kind = NetworkActionKind.Send,
			TargetID = targetID,
			Data = data,
			TransferMode = mode,
			TransferChannel = channel,
			ExceptPeer = -1
		};

		public static PendingNetworkAction Broadcast(byte[] data, TransferMode mode, int channel, int[]? exceptPeers) => new()
		{
			Kind = NetworkActionKind.Broadcast,
			Data = data,
			TransferMode = mode,
			TransferChannel = channel,
			ExceptPeer = -1,
			ExceptPeers = exceptPeers
		};

		public static PendingNetworkAction BroadcastExcept(byte[] data, TransferMode mode, int channel, int exceptPeer) => new()
		{
			Kind = NetworkActionKind.Broadcast,
			Data = data,
			TransferMode = mode,
			TransferChannel = channel,
			ExceptPeer = exceptPeer
		};

		public static PendingNetworkAction Disconnect(int targetID, bool force) => new()
		{
			Kind = NetworkActionKind.Disconnect,
			TargetID = targetID,
			ExceptPeer = -1,
			Force = force
		};
	}

	private enum DeferredNetworkEventKind : byte
	{
		PeerConnected,
		PeerDisconnected,
		ClientConnected,
		ClientDisconnected,
		ClientError,
		MessageReceived
	}

	private readonly struct DeferredNetworkEvent
	{
		public DeferredNetworkEventKind Kind { get; init; }
		public int PeerID { get; init; }
		public byte[]? Data { get; init; }
		public TransferMode TransferMode { get; init; }
		public NetInstanceErrorEnum Error { get; init; }
		public double ReceiveTime { get; init; }

		public static DeferredNetworkEvent PeerConnected(int peerID) => new() { Kind = DeferredNetworkEventKind.PeerConnected, PeerID = peerID };
		public static DeferredNetworkEvent PeerDisconnected(int peerID) => new() { Kind = DeferredNetworkEventKind.PeerDisconnected, PeerID = peerID };
		public static DeferredNetworkEvent ClientConnected() => new() { Kind = DeferredNetworkEventKind.ClientConnected };
		public static DeferredNetworkEvent ClientDisconnected() => new() { Kind = DeferredNetworkEventKind.ClientDisconnected };
		public static DeferredNetworkEvent ClientError(NetInstanceErrorEnum error) => new() { Kind = DeferredNetworkEventKind.ClientError, Error = error };
		public static DeferredNetworkEvent MessageReceived(int peerID, byte[] data, TransferMode mode) => new()
		{
			Kind = DeferredNetworkEventKind.MessageReceived,
			ReceiveTime = Time.GetTicksUsec() / 1e6,
			PeerID = peerID,
			Data = data,
			TransferMode = mode
		};
	}
}

public enum AuthorityMode
{
	Server,
	Authority,
	Any
}


public enum TransferMode
{
	Reliable = (int)ENetPacketPeer.FlagReliable,
	UnreliableOrdered = (int)ENetPacketPeer.FlagUnreliableFragment,
	Unreliable = (int)ENetPacketPeer.FlagUnsequenced,
}

public class NetworkException(string err) : Exception(err) { }
