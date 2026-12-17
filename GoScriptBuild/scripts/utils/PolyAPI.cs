// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;

namespace GoScriptBuild.Utils;

public static class GoScriptBuildAPI
{
	private static readonly GSBHttpClient _client = new();

	public static void SetAuthToken(string userToken)
	{
		// Remove Authorization if exists
		_client.DefaultRequestHeaders.Remove("Authorization");
		_client.DefaultRequestHeaders.Add("Authorization", "Bearer " + userToken);
	}

	public static void ClearAuthToken()
	{
		_client.DefaultRequestHeaders.Remove("Authorization");
	}

	public static Task<APIUserInfo> GetUserFromID(int userID)
	{
		return _client.GetFromJsonAsync(
			Globals.ApiUrl("/v1/users/" + userID.ToString()),
			APIGenerationContext.Default.APIUserInfo
		);
	}

	public static Task<APIMeResponse> GetCurrentUser()
	{
		return _client.GetFromJsonAsync(
			Globals.MainUrl("/api/users/me"),
			APIGenerationContext.Default.APIMeResponse
		);
	}

	public static async Task<APIJoinPlaceResponse> RequestJoinGame(APIJoinPlaceRequest req)
	{
		HttpResponseMessage response = await _client.PostAsJsonAsync(
			Globals.MainUrl("/api/places/join"),
			req,
			APIGenerationContext.Default.APIJoinPlaceRequest
		);

		response.EnsureSuccessStatusCode();

		APIJoinPlaceResponse result = await response.Content.ReadFromJsonAsync(
			APIGenerationContext.Default.APIJoinPlaceResponse
		);

		return result;
	}

	public static Task<APIAvatarResponse> GetUserAvatarFromID(int userID)
	{
		return _client.GetFromJsonAsync(
			Globals.ApiUrl("/v1/users/" + userID.ToString() + "/avatar"),
			APIGenerationContext.Default.APIAvatarResponse
		);
	}

	public static Task<APIPlaceInfo> GetWorldFromID(int placeID)
	{
		return _client.GetFromJsonAsync(
			Globals.ApiUrl("/v1/places/" + placeID.ToString()),
			APIGenerationContext.Default.APIPlaceInfo
		);
	}
	public static Task<APIGuildInfo> GetGuildFromID(int guildID)
	{
		return _client.GetFromJsonAsync(
			Globals.ApiUrl("/v1/guilds/" + guildID.ToString()),
			APIGenerationContext.Default.APIGuildInfo
		);
	}

	public static async Task<APIGuildMembershipLookup?> GetGuildMember(int guildID, int userID)
	{
		if (guildID <= 0 || userID <= 0) return null;
		using var response = await _client.GetAsync(Globals.ApiUrl($"/v1/guilds/{guildID}/member/{userID}"));
		if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
		response.EnsureSuccessStatusCode();
		return await response.Content.ReadFromJsonAsync(APIGenerationContext.Default.APIGuildMembershipLookup);
	}

	public static Task<APIGuildCreateResponse> CreateGuild(APIGuildCreateRequest req)
	{
		return _client.PostAsJsonAsync(
			Globals.MainUrl("/api/guilds"),
			req,
			APIGenerationContext.Default.APIGuildCreateRequest
		).ContinueWith(async t =>
		{
			var resp = await t;
			resp.EnsureSuccessStatusCode();
			return await resp.Content.ReadFromJsonAsync(APIGenerationContext.Default.APIGuildCreateResponse);
		}).Unwrap();
	}

	public static Task<APIGuildMemberActionResponse> GuildMemberAction(int guildID, APIGuildMemberActionRequest req)
	{
		return _client.PostAsJsonAsync(
			Globals.MainUrl($"/api/guilds/{guildID}/members"),
			req,
			APIGenerationContext.Default.APIGuildMemberActionRequest
		).ContinueWith(async t =>
		{
			var resp = await t;
			resp.EnsureSuccessStatusCode();
			return await resp.Content.ReadFromJsonAsync(APIGenerationContext.Default.APIGuildMemberActionResponse);
		}).Unwrap();
	}

	public static async Task<APIGuildRole[]?> GetGuildRoles(int guildID)
	{
		var result = await _client.GetFromJsonAsync(
			Globals.MainUrl($"/api/guilds/{guildID}/roles"),
			APIGenerationContext.Default.APIGuildRolesResponse
		);
		return result.Roles;
	}

	public static Task<APIGuildRoleResponse> CreateOrUpdateGuildRole(int guildID, APIGuildRoleRequest req)
	{
		return _client.PostAsJsonAsync(
			Globals.MainUrl($"/api/guilds/{guildID}/roles"),
			req,
			APIGenerationContext.Default.APIGuildRoleRequest
		).ContinueWith(async t =>
		{
			var resp = await t;
			resp.EnsureSuccessStatusCode();
			return await resp.Content.ReadFromJsonAsync(APIGenerationContext.Default.APIGuildRoleResponse);
		}).Unwrap();
	}

	public static async Task<APIGuildRoleResponse> DeleteGuildRole(int guildID, int roleID)
	{
		string url = Globals.MainUrl($"/api/guilds/{guildID}/roles?role_id={roleID}");
		using var msg = new HttpRequestMessage(HttpMethod.Delete, url);
		var resp = await _client.SendAsync(msg);
		resp.EnsureSuccessStatusCode();
		return await resp.Content.ReadFromJsonAsync(APIGenerationContext.Default.APIGuildRoleResponse);
	}

	public static async Task<APIGuildWallPost[]?> GetGuildWallPosts(int guildID)
	{
		var result = await _client.GetFromJsonAsync(
			Globals.MainUrl($"/api/guilds/{guildID}/wall"),
			APIGenerationContext.Default.APIGuildWallResponse
		);
		return result.Posts;
	}

	public static Task<APIGuildWallPostResponse> CreateGuildWallPost(int guildID, APIGuildWallPostRequest req)
	{
		return _client.PostAsJsonAsync(
			Globals.MainUrl($"/api/guilds/{guildID}/wall"),
			req,
			APIGenerationContext.Default.APIGuildWallPostRequest
		).ContinueWith(async t =>
		{
			var resp = await t;
			resp.EnsureSuccessStatusCode();
			return await resp.Content.ReadFromJsonAsync(APIGenerationContext.Default.APIGuildWallPostResponse);
		}).Unwrap();
	}

	public static async Task<APIGuildWallPostResponse> DeleteGuildWallPost(int guildID, int postID)
	{
		string url = Globals.MainUrl($"/api/guilds/{guildID}/wall?post_id={postID}");
		using var msg = new HttpRequestMessage(HttpMethod.Delete, url);
		var resp = await _client.SendAsync(msg);
		resp.EnsureSuccessStatusCode();
		return await resp.Content.ReadFromJsonAsync(APIGenerationContext.Default.APIGuildWallPostResponse);
	}

	public static Task<APIPlaceHeartbeatResponse> SendPlaceHeartbeat(int placeID, APIPlaceHeartbeatRequest req)
	{
		return _client.PostAsJsonAsync(
			Globals.MainUrl($"/api/places/{placeID}/heartbeat"),
			req,
			APIGenerationContext.Default.APIPlaceHeartbeatRequest
		).ContinueWith(async t =>
		{
			var resp = await t;
			resp.EnsureSuccessStatusCode();
			return await resp.Content.ReadFromJsonAsync(APIGenerationContext.Default.APIPlaceHeartbeatResponse);
		}).Unwrap();
	}

	public static Task<APIPlaceStatusResponse> GetPlaceStatus(int placeID)
	{
		return _client.GetFromJsonAsync(
			Globals.MainUrl($"/api/places/{placeID}/heartbeat"),
			APIGenerationContext.Default.APIPlaceStatusResponse
		);
	}

	// A world's achievements are kept on the website, one list per world.
	public static Task<APIWorldAchievementList> GetWorldAchievements(int placeID)
	{
		return _client.GetFromJsonAsync(
			Globals.MainUrl($"/api/places/{placeID}/achievements"),
			APIGenerationContext.Default.APIWorldAchievementList
		);
	}

	public static Task<APIPlaceMedia[]?> GetWorldMedia(int placeID)
	{
		return _client.GetFromJsonAsync(
			Globals.ApiUrl("/v1/places/" + placeID.ToString() + "/media"),
			APIGenerationContext.Default.APIPlaceMediaArray
		);
	}

	public static Task<APIWorldOfTheWeekResponse> GetWorldOfTheWeek()
	{
		return _client.GetFromJsonAsync(
			Globals.ApiUrl("/v1/places/world-of-the-week"),
			APIGenerationContext.Default.APIWorldOfTheWeekResponse
		);
	}

	public static Task<APIFeedPostRoot> GetFeedPosts(int page = 1)
	{
		return _client.GetFromJsonAsync(
			Globals.MainUrl("/api/feed?page=" + page.ToString()),
			APIGenerationContext.Default.APIFeedPostRoot
		);
	}

	public static Task<APIWorldsRoot> GetWorlds(int page = 1)
	{
		return _client.GetFromJsonAsync(
			Globals.MainUrl("/api/places?page=" + page.ToString()),
			APIGenerationContext.Default.APIWorldsRoot
		);
	}

	public static Task<APIStoreItem> GetStoreItem(int id)
	{
		return _client.GetFromJsonAsync(
			Globals.ApiUrl("/v1/store/" + id),
			APIGenerationContext.Default.APIStoreItem
		);
	}

#if CREATOR
	/// <summary>
	/// Reads the website library for the Creator toolbox. <paramref name="mine"/> lists the
	/// signed-in account's own uploads, including private ones.
	/// </summary>
	public static Task<APILibraryResponse> GetLibrary(LibraryQueryTypeEnum type, int page = 1, string searchQuery = "", bool mine = false)
	{
		string queryType = type switch
		{
			LibraryQueryTypeEnum.Model => "model",
			LibraryQueryTypeEnum.Image => "decal",
			LibraryQueryTypeEnum.Audio => "audio",
			LibraryQueryTypeEnum.Mesh => "mesh",
			LibraryQueryTypeEnum.Addon => "addon",
			LibraryQueryTypeEnum.Shirt => "shirt",
			LibraryQueryTypeEnum.Pants => "pants",
			LibraryQueryTypeEnum.Hat => "hat",
			_ => "all"
		};

		// A search with spaces or symbols must be escaped, or the request is rejected.
		string query = $"page={page}&type={queryType}"
			+ (string.IsNullOrWhiteSpace(searchQuery) ? "" : $"&search={System.Uri.EscapeDataString(searchQuery.Trim())}")
			+ (mine ? "&mine=1" : "");

		return _client.GetFromJsonAsync(
			Globals.MainUrl($"/api/library?{query}"),
			APIGenerationContext.Default.APILibraryResponse
		);
	}
#endif

	public static Task<string> GetProfanityList()
	{
		return _client.GetStringAsync(Globals.ApiUrl("/v1/game/server/profanity"));
	}
}
