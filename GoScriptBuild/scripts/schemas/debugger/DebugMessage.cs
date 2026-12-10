// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using MemoryPack;
using System.Collections.Generic;
using static GoScriptBuild.Scripting.LogDispatcher;

namespace GoScriptBuild.Schemas.Debugger;

[MemoryPackable]
[MemoryPackUnion(0, typeof(MessageClientData))]
[MemoryPackUnion(1, typeof(MessageShutdown))]
[MemoryPackUnion(2, typeof(MessageLaunchWorld))]
[MemoryPackUnion(3, typeof(MessageNewServerRequest))]
[MemoryPackUnion(4, typeof(MessageNewServerResponse))]
[MemoryPackUnion(5, typeof(MessageServerReady))]
[MemoryPackUnion(6, typeof(MessageLogDispatch))]
[MemoryPackUnion(7, typeof(MessageObjPropChange))]
[MemoryPackUnion(8, typeof(MessagePlayerList))]
[MemoryPackUnion(9, typeof(MessageAdminCommand))]
[MemoryPackUnion(10, typeof(MessageBanList))]
public partial interface IDebugMessage
{
}

[MemoryPackable]
public partial class MessageClientData : IDebugMessage
{
	public string DebugID = "";
	public int ProcessID = 0;
}

[MemoryPackable]
public partial class MessageShutdown : IDebugMessage { }


[MemoryPackable]
public partial class MessageLaunchWorld : IDebugMessage { }

[MemoryPackable]
public partial class MessageNewServerRequest : IDebugMessage
{
	public string WorldPath = "";
}

[MemoryPackable]
public partial class MessageNewServerResponse : IDebugMessage
{
	public string WorldPath = "";
	public string DebugID = "";
	public string Address = "";
	public int Port = 0;
}

[MemoryPackable]
public partial class MessageServerReady : IDebugMessage
{
}

[MemoryPackable]
public partial class MessageObjPropChange : IDebugMessage
{
	public string ObjectID = "";
	public string PropertyName = "";
	public byte[] PropertyValue = [];
}

[MemoryPackable]
public partial class MessageLogDispatch : IDebugMessage
{
	public LogTypeEnum LogType;
	public LogFromEnum LogFrom;
	public string Content = "";
}

[MemoryPackable]
public partial class PlayerInfo
{
	public string Name = "";
	public int UserID = 0;
	public int PeerID = 0;
	public int Ping = 0;
	public bool IsAdmin = false;
	public bool IsHost = false;
}

[MemoryPackable]
public partial class MessagePlayerList : IDebugMessage
{
	public List<PlayerInfo> Players = [];
}

[MemoryPackable]
public partial class MessageAdminCommand : IDebugMessage
{
	public string Command = "";
	public string Username = "";
	public string Reason = "";
	public long DurationMinutes = 0;
}

[MemoryPackable]
public partial class BanInfo
{
	public string Name = "";
	public int UserID = 0;
	public string Reason = "";
	public long Expiry = 0;
}

[MemoryPackable]
public partial class MessageBanList : IDebugMessage
{
	public List<BanInfo> Bans = [];
}
