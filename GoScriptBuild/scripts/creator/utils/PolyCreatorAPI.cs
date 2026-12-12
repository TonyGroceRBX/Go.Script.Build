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

namespace GoScriptBuild.Creator.Utils;

public static class GoScriptBuildCreatorAPI
{
	public const bool IsLocalMode = true;
	private static readonly GSBHttpClient _client = new();

	public static int UserID { get; private set; } = 1;
	public static APIUserInfo UserInfo { get; private set; }
	public static string Token { get; private set; } = "";

	public static event Action<int>? LaunchPlaceRequest;
	public static event Action? UserAuthenticated;
	public static bool IsUserAuthenticated { get; private set; } = true;

	public static void SetToken(string token)
	{
		Token = token;
		_client.DefaultRequestHeaders.Add("Authorization", token);
	}

	public static async Task LoginWithToken(string token)
	{
		SetToken(token);
		try
		{
			CreatorAuthResponse res = await _client.GetFromJsonAsync(Globals.ApiEndpoint.PathJoin("/v1/creator/token-data"), CreatorAPIGenerationContext.Default.CreatorAuthResponse);
			UserID = res.UserID;
			if (res.PlaceID.HasValue)
			{
				LaunchPlaceRequest?.Invoke(res.PlaceID.Value);
			}

			UserInfo = await GoScriptBuildAPI.GetUserFromID(UserID);
		}
		catch (HttpRequestException)
		{
		}
		IsUserAuthenticated = true;
		UserAuthenticated?.Invoke();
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
