// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using GoScriptBuild.Client.WebAPI.Interfaces;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GoScriptBuild.Client.WebAPI;

public static class GoScriptBuildServerAPI
{
	internal static string AuthToken = "";
	// Defaults to the website-backed implementation so dedicated servers can validate site tokens out of the box.
	internal static IServerInterface? ServerInterface { get; set; } = new GSBSiteServerInterface();

	public static void SetAuthToken(string userToken)
	{
		AuthToken = userToken;
		ServerInterface?.SetToken(userToken);
	}

	public static Task<byte[]> DownloadWorld(int worldID)
	{
		if (ServerInterface == null) throw new MissingComponentException("Missing server interface component");
		return ServerInterface.DownloadWorld(worldID);
	}

	public static Task<APIHeartbeatResponse> SendHeartbeat(int[] playerIDs)
	{
		if (ServerInterface == null) throw new MissingComponentException("Missing server interface component");
		return ServerInterface.Heartbeat(playerIDs);
	}

	public static Task<APIValidateResponse> ValidatePlayer(string token, int? placeID = null)
	{
		if (ServerInterface == null) throw new MissingComponentException("Missing server interface component");
		return ServerInterface.ValidatePlayer(token, placeID);
	}

	public static Task LogServerEvent(ServerEventType eventType, Dictionary<string, string>? data = null)
	{
		if (ServerInterface == null) throw new MissingComponentException("Missing server interface component");
		return ServerInterface.LogEvent(eventType, data);
	}
}
