// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Shared;
using System;
using System.Net.Http;
using HttpClient = System.Net.Http.HttpClient;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace GoScriptBuild.Client.WebAPI;

/// <summary>
/// Client and Creator share a website session. Game servers receive only one-use tickets.
/// Token file: user://site_account.cfg
/// </summary>
public static class SiteAccount
{
	private const string File = "user://site_account.cfg";
	private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };

	public static string Token { get; private set; } = "";
	public static string Username { get; private set; } = "";
	public static bool IsSignedIn => !string.IsNullOrEmpty(Token);

	/// <summary>Loads the saved token. Returns true if one exists (it may have expired; use <see cref="VerifyAsync"/>).</summary>
	public static bool Load()
	{
		ConfigFile cfg = new();
		if (cfg.Load(File) != Error.Ok) return false;
		Token = (string)cfg.GetValue("account", "token", "");
		Username = (string)cfg.GetValue("account", "username", "");
		return IsSignedIn;
	}

	public static async Task<string?> RequestHostedJoinAsync(Guid server, int place, string lobby, string session, HttpMessageHandler handler)
	{
		using HttpClient client = new(handler) { Timeout = TimeSpan.FromSeconds(20) };
		using HttpRequestMessage request = new(HttpMethod.Post, Globals.ApiUrl($"/api/servers/{server:D}/join"));
		request.Headers.Authorization = new("Bearer", session);
		request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
		using var response = await client.SendAsync(request);
		if (response.StatusCode == System.Net.HttpStatusCode.Accepted) return null;
		response.EnsureSuccessStatusCode();
		using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
		var root = doc.RootElement;
		if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("uri", out var uri) ||
			uri.ValueKind != JsonValueKind.String || Globals.ParseHostedJoin(uri.GetString()) is not { } target ||
			target.Server != server || target.Place != place || target.Lobby != lobby)
			throw new JsonException("Invalid hosted join destination.");
		return uri.GetString();
	}

	/// <summary>
	/// Buys a catalog item for the signed-in player, from the player's own Client, at the price the
	/// in-game prompt showed (Coins; Bucks items are priced at 100 Coins each). Game servers never
	/// spend a player's money: the server only checks ownership afterwards. Returns null on success
	/// (or when the item is already owned), otherwise a message for the player.
	/// </summary>
	public static async Task<string?> BuyForGameAsync(int assetId, int expectedPrice, string? session = null, HttpMessageHandler? handler = null)
	{
		session ??= Token;
		if (string.IsNullOrEmpty(session)) return "Sign in to the Client with your GoScriptBuild account to buy items.";
		using HttpClient client = handler == null ? new() { Timeout = TimeSpan.FromSeconds(20) } : new(handler) { Timeout = TimeSpan.FromSeconds(20) };
		using HttpRequestMessage request = new(HttpMethod.Post, Globals.ApiUrl("/api/catalog/buy"));
		request.Headers.Authorization = new("Bearer", session);
		string body = "{\"asset_id\":" + assetId.ToString(System.Globalization.CultureInfo.InvariantCulture) +
			",\"currency\":\"auto\",\"expected_price\":" + expectedPrice.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}";
		request.Content = new StringContent(body, Encoding.UTF8, "application/json");
		try
		{
			using var response = await client.SendAsync(request);
			if (response.IsSuccessStatusCode) return null;
			string text = await response.Content.ReadAsStringAsync();
			string? error = null;
			try
			{
				using var doc = JsonDocument.Parse(text);
				if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String)
					error = e.GetString();
			}
			catch (JsonException) { }
			if (response.StatusCode == System.Net.HttpStatusCode.Conflict && error == "Already owned") return null;
			if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) return "Your sign-in expired. Sign in to the Client again to buy items.";
			return string.IsNullOrWhiteSpace(error) ? "The purchase did not go through." : error;
		}
		catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
		{
			return "Could not reach goscriptbuild.com. Try again.";
		}
	}

	public static void SetToken(string token, string username)
	{
		Token = token; Username = username;
		ConfigFile cfg = new();
		cfg.SetValue("account", "token", token);
		cfg.SetValue("account", "username", username);
		cfg.Save(File);
	}

	public static void SignOut()
	{
		Token = ""; Username = "";
		DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(File));
	}

	/// <summary>Asks the website whether the saved token is still good. Network errors keep the token (offline play).</summary>
	public static async Task<bool> VerifyAsync()
	{
		if (!IsSignedIn) return false;
		try
		{
			using HttpRequestMessage req = new(HttpMethod.Get, BrandConfig.MainEndpoint + "api/auth/me");
			req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Token);
			using HttpResponseMessage res = await _http.SendAsync(req);
			if (res.StatusCode == System.Net.HttpStatusCode.Unauthorized) { SignOut(); return false; }
			if (!res.IsSuccessStatusCode) return false;
			using JsonDocument doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync());
			if (!doc.RootElement.TryGetProperty("user", out JsonElement user) || user.ValueKind != JsonValueKind.Object)
			{
				SignOut();
				return false;
			}
			return true;
		}
		catch { return false; }
	}

	/// <summary>Signs in with the website account. Returns null on success or a message to show the user.</summary>
	public static async Task<string?> LoginAsync(string username, string password, string? totp = null, Func<bool>? accept = null)
	{
		try
		{
			string body = JsonSerializer.Serialize(new { username, password, totp });
			using StringContent content = new(body, Encoding.UTF8, "application/json");
			using HttpResponseMessage res = await _http.PostAsync(BrandConfig.MainEndpoint + "api/auth/login", content);
			using JsonDocument doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync());
			JsonElement root = doc.RootElement;
			if (res.IsSuccessStatusCode && root.TryGetProperty("token", out JsonElement t) && !string.IsNullOrEmpty(t.GetString()))
			{
				string name = root.TryGetProperty("user", out JsonElement u) && u.TryGetProperty("username", out JsonElement n) ? n.GetString() ?? username : username;
				if (accept != null && !accept()) return "Sign-in cancelled.";
				SetToken(t.GetString()!, name);
				return null;
			}
			if (root.TryGetProperty("totp_required", out JsonElement need) && need.GetBoolean()) return "TOTP_REQUIRED";
			return root.TryGetProperty("error", out JsonElement e) ? e.GetString() ?? "Login failed." : "Login failed.";
		}
		catch (Exception ex) { return "Could not reach goscriptbuild.com: " + ex.Message; }
	}

	public sealed class DeviceAuthInfo
	{
		public string DeviceCode { get; set; } = "";
		public string UserCode { get; set; } = "";
		public string VerificationUri { get; set; } = "";
		public string VerificationUriComplete { get; set; } = "";
		public int ExpiresIn { get; set; } = 600;
		public int Interval { get; set; } = 2;
	}

	public enum DevicePollStatus { Pending, SlowDown, Approved, Denied, Expired, Error }

	public readonly struct DevicePollResult
	{
		public DevicePollStatus Status { get; init; }
		public string? Error { get; init; }
		public string? Token { get; init; }
		public string? Username { get; init; }
	}

	/// <summary>Starts a browser-based sign-in. The returned code is shown to the user; the device code never leaves this process.</summary>
	public static async Task<DeviceAuthInfo?> BeginDeviceSignInAsync()
	{
		try
		{
			using HttpResponseMessage res = await _http.PostAsync(BrandConfig.MainEndpoint + "api/auth/device/start", new StringContent("{}", Encoding.UTF8, "application/json"));
			if (!res.IsSuccessStatusCode) return null;
			using JsonDocument doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync());
			JsonElement root = doc.RootElement;
			if (!root.TryGetProperty("device_code", out JsonElement dc) || string.IsNullOrEmpty(dc.GetString())) return null;
			return new DeviceAuthInfo
			{
				DeviceCode = dc.GetString()!,
				UserCode = root.TryGetProperty("user_code", out JsonElement uc) ? uc.GetString() ?? "" : "",
				VerificationUri = root.TryGetProperty("verification_uri", out JsonElement vu) ? vu.GetString() ?? "" : "",
				VerificationUriComplete = root.TryGetProperty("verification_uri_complete", out JsonElement vc) ? vc.GetString() ?? "" : "",
				ExpiresIn = root.TryGetProperty("expires_in", out JsonElement ei) && ei.TryGetInt32(out int e) ? e : 600,
				Interval = root.TryGetProperty("interval", out JsonElement iv) && iv.TryGetInt32(out int i) ? Math.Max(1, i) : 2,
			};
		}
		catch { return null; }
	}

	/// <summary>Polls once. The live caller must explicitly accept and store an approved session.</summary>
	public static async Task<DevicePollResult> PollDeviceSignInAsync(DeviceAuthInfo info)
	{
		try
		{
			string body = JsonSerializer.Serialize(new { device_code = info.DeviceCode });
			using StringContent content = new(body, Encoding.UTF8, "application/json");
			using HttpResponseMessage res = await _http.PostAsync(BrandConfig.MainEndpoint + "api/auth/device/poll", content);
			using JsonDocument doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync());
			JsonElement root = doc.RootElement;
			if (res.IsSuccessStatusCode && root.TryGetProperty("token", out JsonElement t) && !string.IsNullOrEmpty(t.GetString()))
			{
				string name = root.TryGetProperty("user", out JsonElement u) && u.TryGetProperty("username", out JsonElement n) ? n.GetString() ?? "" : "";
				return new DevicePollResult { Status = DevicePollStatus.Approved, Token = t.GetString(), Username = name };
			}
			string? error = root.TryGetProperty("error", out JsonElement e) ? e.GetString() : null;
			return error switch
			{
				"authorization_pending" => new DevicePollResult { Status = DevicePollStatus.Pending },
				"slow_down" => new DevicePollResult { Status = DevicePollStatus.SlowDown },
				"access_denied" => new DevicePollResult { Status = DevicePollStatus.Denied },
				"expired_token" => new DevicePollResult { Status = DevicePollStatus.Expired },
				_ => new DevicePollResult { Status = DevicePollStatus.Error, Error = error ?? $"HTTP {(int)res.StatusCode}" },
			};
		}
		catch (Exception ex) { return new DevicePollResult { Status = DevicePollStatus.Error, Error = ex.Message }; }
	}
}
