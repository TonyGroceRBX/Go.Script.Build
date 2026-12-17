// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using System;
using System.Collections.Generic;
using System.Globalization;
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
	public static bool IsLocalMode => true;
	private static readonly GSBHttpClient _client = new();

	public static int UserID { get; private set; }
	public static APIUserInfo UserInfo { get; private set; }
	public static string Token { get; private set; } = "";

	public static event Action? UserAuthenticated;
	public static bool IsUserAuthenticated { get; private set; }

	public static void SetToken(string? token)
	{
		Token = token?.Trim() ?? "";
		if (Token.Length == 0) GoScriptBuild.Utils.GoScriptBuildAPI.ClearAuthToken();
		else GoScriptBuild.Utils.GoScriptBuildAPI.SetAuthToken(Token);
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

	/// <summary>Lists the signed-in creator's place listings from the website.</summary>
	public static async Task<CreatorPlaceItem[]> GetPublishedWorlds()
	{
		if (Token.Length == 0) return [];
		try
		{
			using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
			using var request = new HttpRequestMessage(HttpMethod.Get, BrandConfig.ApiEndpoint + "api/creator/my-creations");
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
			using var response = await http.SendAsync(request);
			if (!response.IsSuccessStatusCode) return [];
			using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
			if (!doc.RootElement.TryGetProperty("places", out var places) || places.ValueKind != JsonValueKind.Array) return [];

			List<CreatorPlaceItem> items = [];
			foreach (JsonElement place in places.EnumerateArray())
			{
				if (!place.TryGetProperty("id", out var idValue) || !idValue.TryGetInt32(out int id) || id <= 0) continue;

				string name = place.TryGetProperty("title", out var title) ? title.GetString() ?? "" : "";
				if (name.Length == 0 && place.TryGetProperty("name", out var nameValue)) name = nameValue.GetString() ?? "";

				bool hasThumbnail = place.TryGetProperty("thumb_key", out var thumb)
					&& thumb.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(thumb.GetString());

				items.Add(new CreatorPlaceItem
				{
					Id = id,
					Name = name.Length > 0 ? name : $"Place #{id}",
					CreatedAt = ReadTimestamp(place, "created_at") ?? DateTime.UtcNow,
					UpdatedAt = ReadTimestamp(place, "updated_at"),
					IconUrl = hasThumbnail ? BrandConfig.ApiEndpoint + $"api/places/{id}/thumb" : "",
					Description = ReadString(place, "description"),
					Genre = ReadString(place, "genre"),
					MaxPlayers = ReadInt(place, "max_players"),
					Address = ReadString(place, "server_ip"),
					Port = ReadInt(place, "server_port"),
				});
			}
			return items.ToArray();
		}
		catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
		{
			GSB.PrintErr($"Could not load published worlds: {ex.Message}");
			return [];
		}
	}

	private static string ReadString(JsonElement obj, string name)
		=> obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

	private static int ReadInt(JsonElement obj, string name)
		=> obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : 0;

	private static DateTime? ReadTimestamp(JsonElement obj, string name)
	{
		if (!obj.TryGetProperty(name, out var value)) return null;
		if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long ms))
			return DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;
		if (value.ValueKind == JsonValueKind.String
			&& DateTime.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out DateTime parsed))
			return parsed.ToLocalTime();
		return null;
	}

	/// <summary>
	/// Uploads the packed world to the website. The site keeps the current world for the
	/// listing, so every player and the Creator read the same file.
	/// </summary>
	public static async Task<CreatorPublishResponse> UploadWorld(byte[] placeData, int placeID = 0, string mainWorldPath = "")
	{
		if (Token.Length == 0)
		{
			string localPath = SaveExport(placeData, placeID > 0 ? $"place-{placeID}" : "place");
			throw new InvalidOperationException($"Sign in with a website account to publish. Saved locally to {localPath} instead.");
		}
		if (placeID <= 0)
		{
			string localPath = SaveExport(placeData, "place");
			throw new InvalidOperationException(
				"This world has no website listing yet. Make the listing on the website (Studio > Worlds), then Publish Project. " +
				$"The world was saved locally to {localPath}.");
		}

		byte[] gzipped = Gzip(placeData);
		using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
		http.DefaultRequestHeaders.UserAgent.ParseAdd($"GoScriptBuild Creator {Globals.AppVersion}");

		using var form = new MultipartFormDataContent();
		MultipartForm.AddField(form, "placeId", placeID.ToString(CultureInfo.InvariantCulture));
		MultipartForm.AddFile(form, "file", gzipped, "world.gsbpacked");

		using HttpResponseMessage response = await http.PostAsync(BrandConfig.ApiEndpoint + "api/creator/worlds", form);
		string body = await response.Content.ReadAsStringAsync();
		if (!response.IsSuccessStatusCode)
		{
			string message = ReadError(body);
			string localPath = SaveExport(placeData, $"place-{placeID}");
			throw new InvalidOperationException(message.Length > 0
				? $"{message} (a local copy is at {localPath})"
				: $"The site refused the world ({(int)response.StatusCode}). A local copy is at {localPath}");
		}

		long bytes = gzipped.Length;
		long version = 0;
		bool restarting = false;
		try
		{
			using JsonDocument doc = JsonDocument.Parse(body);
			if (doc.RootElement.TryGetProperty("bytes", out var size) && size.TryGetInt64(out long parsedSize)) bytes = parsedSize;
			if (doc.RootElement.TryGetProperty("version", out var ver) && ver.TryGetInt64(out long parsedVersion)) version = parsedVersion;
			restarting = doc.RootElement.TryGetProperty("restarting",out var state) && state.ValueKind == JsonValueKind.True;
		}
		catch (JsonException) { }

		return new CreatorPublishResponse
		{
			Id = placeID,
			Status = "published",
			Link = BrandConfig.MainEndpoint + "worlds/" + placeID,
			Bytes = bytes,
			Version = version,
			Restarting = restarting,
		};
	}

	/// <summary>
	/// Uploads a packed model to the website library. The site needs a verified email,
	/// an authenticator app and, for paid types, enough GSB Bucks before it stores the file.
	/// </summary>
	public static async Task<CreatorPublishResponse> UploadModel(byte[] modelData, int modelId = 0, string name = "Model", string description = "", bool isPublic = true,
		string assetType = "model", string fileExtension = ".gsbpacked")
	{
		if (Token.Length == 0)
		{
			string localPath = SaveExport(modelData, modelId > 0 ? $"model-{modelId}" : "model");
			throw new InvalidOperationException($"Sign in with a website account to publish. Saved locally to {localPath} instead.");
		}

		string safeName = string.IsNullOrWhiteSpace(name) ? "Model" : name.Trim();
		if (safeName.Length > 60) safeName = safeName[..60];

		// The site stores the payload gzipped and unpacks it with a size cap.
		byte[] gzipped = Gzip(modelData);
		Dictionary<string, object> metaFields = new()
		{
			["name"] = safeName,
			["description"] = description ?? "",
			["asset_type"] = assetType,
			["is_public"] = isPublic,
		};
		// A second publish of the same model replaces that asset. Without the id the
		// site made a new library item every time.
		if (modelId > 0) metaFields["assetId"] = modelId;
		string meta = JsonSerializer.Serialize(metaFields);

		using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
		http.DefaultRequestHeaders.UserAgent.ParseAdd($"GoScriptBuild Creator {Globals.AppVersion}");

		using var form = new MultipartFormDataContent();
		MultipartForm.AddField(form, "kind", "asset");
		MultipartForm.AddField(form, "meta", meta);
		MultipartForm.AddFile(form, "file", gzipped, safeName.Replace(' ', '_') + fileExtension);

		using HttpResponseMessage response = await http.PostAsync(BrandConfig.ApiEndpoint + "api/creator/publish", form);
		string body = await response.Content.ReadAsStringAsync();

		if (!response.IsSuccessStatusCode)
		{
			string message = ReadError(body);
			string localPath = SaveExport(modelData, modelId > 0 ? $"model-{modelId}" : "model");
			throw new InvalidOperationException(message.Length > 0
				? $"{message} (a local copy is at {localPath})"
				: $"The site refused the upload ({(int)response.StatusCode}). A local copy is at {localPath}");
		}

		try
		{
			using JsonDocument doc = JsonDocument.Parse(body);
			JsonElement root = doc.RootElement;
			int id = root.TryGetProperty("id", out var idValue) && idValue.TryGetInt32(out int parsed) ? parsed : 0;
			string status = root.TryGetProperty("status", out var st) ? st.GetString() ?? "" : "";
			return new CreatorPublishResponse
			{
				Id = id,
				Status = status,
				Link = id > 0 ? BrandConfig.MainEndpoint + "shop/" + id : BrandConfig.MainEndpoint + "create",
			};
		}
		catch (JsonException)
		{
			return new CreatorPublishResponse { Status = "pending", Link = BrandConfig.MainEndpoint + "create" };
		}
	}

	private static byte[] Gzip(byte[] data)
	{
		using MemoryStream output = new();
		using (System.IO.Compression.GZipStream gzip = new(output, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
		{
			gzip.Write(data, 0, data.Length);
		}
		return output.ToArray();
	}

	private static string ReadError(string body)
	{
		try
		{
			using JsonDocument doc = JsonDocument.Parse(body);
			if (doc.RootElement.TryGetProperty("error", out var error)) return error.GetString() ?? "";
		}
		catch (JsonException) { }
		return "";
	}

	private static string SaveExport(byte[] data, string name)
	{
		try
		{
			string dir = ProjectSettings.GlobalizePath("user://exports");
			DirAccess.MakeDirRecursiveAbsolute(dir);
			string path = Path.Combine(dir, name + ".gsbpacked");
			File.WriteAllBytes(path, data);
			return path;
		}
		catch (Exception ex)
		{
			GSB.PrintErr($"Could not write {name}.gsbpacked: {ex.Message}");
			return "";
		}
	}
}
