// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using GoScriptBuild.Client.WebAPI.Interfaces;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace GoScriptBuild.Client.WebAPI;

/// <summary>
/// Redeems single-use tickets, never a player's website session.
/// </summary>
public sealed class GSBSiteServerInterface : IServerInterface
{
	private readonly HttpClient _client;
	private readonly string _validateUrl;

	public GSBSiteServerInterface() : this(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false },
		Environment.GetEnvironmentVariable("GSB_SERVER_ID"), Environment.GetEnvironmentVariable("GSB_API_BASE_URL"),
		Environment.GetEnvironmentVariable("GSB_SERVER_SECRET")) { }

	public GSBSiteServerInterface(HttpMessageHandler handler, string? serverId = null, string? origin = null, string? machineKey = null)
	{
		_client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
		const string path = "/v1/game/server/validate";
		_validateUrl = Globals.ApiUrl(path);
		if (serverId == null) return;
		if (!Guid.TryParseExact(serverId, "D", out var id) || string.IsNullOrWhiteSpace(machineKey) ||
			!Uri.TryCreate(origin, UriKind.Absolute, out var api) || api.UserInfo.Length != 0 ||
			(api.Scheme != "https" && !(api.Scheme == "http" && api.IsLoopback)))
			throw new InvalidOperationException("Invalid hosted server configuration.");
		_validateUrl = new Uri(api, path).AbsoluteUri;
		_client.DefaultRequestHeaders.Add("X-GSB-Server", id.ToString());
		_client.DefaultRequestHeaders.Authorization = new("Bearer", machineKey);
	}

	public void SetToken(string token) { }

	public Task<byte[]> DownloadWorld(int worldID) =>
		throw new NotSupportedException("Worlds are hosted by their creators, not by the website.");

	public Task<APIHeartbeatResponse> Heartbeat(int[] playerIDs) =>
		Task.FromResult(new APIHeartbeatResponse { Success = true, Remove = [] });

	public async Task<APIValidateResponse> ValidatePlayer(string token, int? placeID = null)
	{
		if (!Globals.IsJoinTicket(token) || placeID is not > 0)
			throw new InvalidOperationException("A join ticket and a positive place ID are required.");
		string body = "{\"ticket\":" + JsonSerializer.Serialize(token) + ",\"placeID\":" + placeID.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}";
		using StringContent content = new(body, Encoding.UTF8, "application/json");
		using HttpResponseMessage response = await _client.PostAsync(_validateUrl, content);
		response.EnsureSuccessStatusCode();
		var identity = JsonSerializer.Deserialize(await response.Content.ReadAsStringAsync(), ServerAPIGenerationContext.Default.APIValidateResponse);
		if (identity.UserID <= 0 || string.IsNullOrWhiteSpace(identity.Username))
			throw new InvalidOperationException("Invalid join response.");
		return identity;
	}

	public Task LogEvent(ServerEventType eventType, Dictionary<string, string>? data = null) => Task.CompletedTask;
}
