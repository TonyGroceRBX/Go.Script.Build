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
/// The player's goscriptbuild.com account as seen by the engine: one saved token shared by the Client, Creator and any
/// server they join. Servers never see the password. They receive the token and ask the website who it belongs to.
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
			return res.IsSuccessStatusCode;
		}
		catch { return true; }
	}

	/// <summary>Signs in with the website account. Returns null on success or a message to show the user.</summary>
	public static async Task<string?> LoginAsync(string username, string password, string? totp = null)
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
				SetToken(t.GetString()!, name);
				return null;
			}
			if (root.TryGetProperty("totp_required", out JsonElement need) && need.GetBoolean()) return "TOTP_REQUIRED";
			return root.TryGetProperty("error", out JsonElement e) ? e.GetString() ?? "Login failed." : "Login failed.";
		}
		catch (Exception ex) { return "Could not reach goscriptbuild.com: " + ex.Message; }
	}
}
