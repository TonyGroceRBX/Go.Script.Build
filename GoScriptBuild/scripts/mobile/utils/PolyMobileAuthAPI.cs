// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Authentication;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace GoScriptBuild.Mobile.Utils;

public static class GoScriptBuildMobileAuthAPI
{
	private static readonly GSBHttpClient _client = new();
	private static string _authState = "";

	public static event Action<APIMeResponse>? UserAuthenticated;
	public static event Action? AskForAuthentication;

	public static APIMeResponse CurrentUserInfo { get; private set; }

	private static MobileAuthData _authData;
	private const string AuthDataPath = "user://auth2";

	public static async void SetupClient()
	{
		_authData = new();

		if (FileAccess.FileExists(AuthDataPath))
		{
			using FileAccess access = FileAccess.Open(AuthDataPath, FileAccess.ModeFlags.Read);
			string data = access.GetAsText();
			access.Close();
			MobileAuthData? auth = JsonSerializer.Deserialize(data, MobileAuthDataGenerationContext.Default.MobileAuthData);
			if (auth != null)
			{
				GSB.Print("Existing auth data exists, using");
				GSB.Print(_authData.Token);
				_authData = auth.Value;
			}
		}

		if (_authData.Token == null)
		{
			AskForAuthentication?.Invoke();
		}
		else
		{
			await LoginWithAuthToken(_authData.Token!);
		}
	}

	private static void SaveAuthData()
	{
		FileAccess authData = FileAccess.Open(AuthDataPath, FileAccess.ModeFlags.Write);
		authData.StoreString(JsonSerializer.Serialize(_authData, MobileAuthDataGenerationContext.Default.MobileAuthData));
		authData.Close();
	}

	public static void Logout()
	{
		GoScriptBuildAPI.ClearAuthToken();
		_authData = new();
		CurrentUserInfo = default;
		if (FileAccess.FileExists(AuthDataPath))
		{
			DirAccess.RemoveAbsolute(AuthDataPath);
		}
		AskForAuthentication?.Invoke();
	}

	public static void StartMobileAuth()
	{
		_authState = Guid.NewGuid().ToString();
		OS.ShellOpen(Globals.MainEndpoint.PathJoin("/auth/mobile?state=" + _authState));
	}

	public static async Task LoginWithCodeAndState(string code, string state)
	{
		using HttpResponseMessage response = await _client.PostAsJsonAsync(Globals.ApiEndpoint.PathJoin("/v1/mobile/token"), new APIMobileTokenRequest()
		{
			Code = code,
			State = state
		}, APIGenerationContext.Default.APIMobileTokenRequest);
		if (response.IsSuccessStatusCode)
		{
			APIMobileTokenResponse tokenRes = await response.Content.ReadFromJsonAsync(APIGenerationContext.Default.APIMobileTokenResponse);
			if (tokenRes.Success)
			{
				await LoginWithAuthToken(tokenRes.Token);
			}
		}
		else
		{
			GSB.PrintErr(response);
			throw new AuthenticationException("Something went wrong");
		}
	}

	public static async Task LoginWithAuthToken(string userToken)
	{
		GoScriptBuildAPI.SetAuthToken(userToken);
		try
		{
			APIMeResponse me = await GoScriptBuildAPI.GetCurrentUser();

			_authData.Username = me.Username;
			_authData.Token = userToken;
			_authData.UserID = me.Id;
			SaveAuthData();
			GSB.Print("Hello!! ", me.Username);

			CurrentUserInfo = me;
			UserAuthenticated?.Invoke(me);
		}
		catch (Exception ex)
		{
			if (OS.IsDebugBuild())
			{
				OS.Alert($"{ex}", "Authentication Failure");
			}
			else
			{
				OS.Alert("Your session has expired, please log back in again.", "Authentication Failure");
			}
			AskForAuthentication?.Invoke();
		}
	}
}


[JsonSerializable(typeof(MobileAuthData))]
internal partial class MobileAuthDataGenerationContext : JsonSerializerContext { }

public struct MobileAuthData
{
	[JsonInclude]
	public string Token { get; set; }

	[JsonInclude]
	public int UserID { get; set; }

	[JsonInclude]
	public string Username { get; set; }
}
