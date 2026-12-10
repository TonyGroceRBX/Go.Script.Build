// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Client.WebAPI.Interfaces;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GoScriptBuild.Client.WebAPI;

/// <summary>
/// Dedicated-server side of the website link. Players present their site token on join; the server asks the
/// website who it belongs to (GET /v1/game/server/validate). Worlds are NOT hosted by the site: creators run
/// their own servers, so DownloadWorld is unsupported and heartbeat/log are best-effort no-ops.
/// </summary>
public sealed class GSBSiteServerInterface : IServerInterface
{
	private readonly GSBHttpClient _client = new();

	public void SetToken(string token) { }

	public Task<byte[]> DownloadWorld(int worldID) =>
		throw new NotSupportedException("Worlds are hosted by their creators, not by the website.");

	public Task<APIHeartbeatResponse> Heartbeat(int[] playerIDs) =>
		Task.FromResult(new APIHeartbeatResponse { Success = true, Remove = [] });

	public async Task<APIValidateResponse> ValidatePlayer(string token)
	{
		string url = Globals.ApiEndpoint.PathJoin("/v1/game/server/validate?token=" + Uri.EscapeDataString(token));
		return await _client.GetFromJsonAsync(url, ServerAPIGenerationContext.Default.APIValidateResponse);
	}

	public Task LogEvent(ServerEventType eventType, Dictionary<string, string>? data = null) => Task.CompletedTask;
}
