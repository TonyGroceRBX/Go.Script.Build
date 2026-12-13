// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Authentication;
using System.Threading.Tasks;
using System.IO;
using System.Text.Json;
using HttpClient = System.Net.Http.HttpClient;

namespace GoScriptBuild.Creator.Utils;

public static class GoScriptBuildCreatorAPI
{
	public const bool IsLocalMode = true;
	private static readonly GSBHttpClient _client = new();

	public static int UserID { get; private set; }
	public static APIUserInfo UserInfo { get; private set; }
	public static string Token { get; private set; } = "";

	public static event Action<int>? LaunchPlaceRequest;
	public static event Action? UserAuthenticated;
	public static bool IsUserAuthenticated { get; private set; }

	public static void SetToken(string? token)
	{
		Token = token?.Trim() ?? "";
		IsUserAuthenticated = false;
		UserID = 0;
		UserInfo = default;
		if (Token.Length == 0) _client.DefaultRequestHeaders.Remove("Authorization");
		else _client.DefaultRequestHeaders["Authorization"] = "Bearer " + Token;
	}

	public static async Task LoginWithToken(string token)
	{
		SetToken(token);
		try
		{
			using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
			using var request = new HttpRequestMessage(HttpMethod.Get, BrandConfig.ApiEndpoint + "api/auth/me");
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
			using var response = await http.SendAsync(request);
			response.EnsureSuccessStatusCode();
			using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
			if (!doc.RootElement.TryGetProperty("user", out var user) || user.ValueKind != JsonValueKind.Object) return;
			if (!user.TryGetProperty("uid", out var uid)) return;
			if (!uid.TryGetInt32(out int userID) || userID <= 0) return;
			if (Token != token) return;
			UserID = userID;
			UserInfo = new APIUserInfo { Id = userID, Username = user.GetProperty("username").GetString() ?? "" };
			IsUserAuthenticated = true;
			UserAuthenticated?.Invoke();
		}
		catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
		{
			// Keep local editing available without claiming a verified website identity.
		}
	}

	public static async Task<CreatorPlaceItem[]> GetPublishedWorlds()
	{
		// local mode: no web API
		return [];
	}

	public static async Task<CreatorPublishResponse> UploadWorld(byte[] placeData, int placeID = 0, string mainWorldPath = "")
	{
		// local mode: save to disk, no web API, auth bypassed
		try { File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "level.gsbpacked"), placeData); } catch { }
		return new CreatorPublishResponse { Link = "local://" + placeID };
	}

	public static async Task<CreatorPublishResponse> UploadModel(byte[] modelData, int modelId = 0)
	{
		// local mode: save to disk, no web API, auth bypassed
		try { File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "model.gsbpacked"), modelData); } catch { }
		return new CreatorPublishResponse { Link = "local://" + modelId };
	}
}
