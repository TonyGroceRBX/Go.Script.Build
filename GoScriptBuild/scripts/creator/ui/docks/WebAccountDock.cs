// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Shared;
using GoScriptBuild.Creator.Utils;
using System;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace GoScriptBuild.Creator.UI.Docks;

/// <summary>
/// Web Account dock - manages GoScriptBuild website authentication for Creator.
/// Persists token in user://auth.cfg (format: token=...).
/// </summary>
[Tool]
public partial class WebAccountDock : Control
{
    private const string AuthFile = "user://auth.cfg";
    private const string WebApiBase = "api/";

    private LineEdit _emailEdit = null!;
    private LineEdit _passwordEdit = null!;
    private Button _loginBtn = null!;
    private Button _logoutBtn = null!;
    private Label _statusLabel = null!;
    private PanelContainer _loggedInPanel = null!;
    private Label _usernameLabel = null!;
    private Label _coinsLabel = null!;
    private Label _bucksLabel = null!;

    public override void _Ready()
    {
        _emailEdit = GetNode<LineEdit>("%EmailEdit");
        _passwordEdit = GetNode<LineEdit>("%PasswordEdit");
        _loginBtn = GetNode<Button>("%LoginBtn");
        _logoutBtn = GetNode<Button>("%LogoutBtn");
        _statusLabel = GetNode<Label>("%StatusLabel");
        _loggedInPanel = GetNode<PanelContainer>("%LoggedInPanel");
        _usernameLabel = GetNode<Label>("%UsernameLabel");
        _coinsLabel = GetNode<Label>("%CoinsLabel");
        _bucksLabel = GetNode<Label>("%BucksLabel");

        _loginBtn.Pressed += OnLoginPressed;
        _logoutBtn.Pressed += OnLogoutPressed;

        LoadSavedToken();
    }

    private void LoadSavedToken()
    {
        try
        {
            string path = ProjectSettings.GlobalizePath(AuthFile);
            if (File.Exists(path))
            {
                string content = File.ReadAllText(path);
                string? token = ParseToken(content);
                if (!string.IsNullOrWhiteSpace(token))
                {
                    GoScriptBuildCreatorAPI.SetToken(token);
                    _ = RefreshUserInfoAsync(token);
                }
            }
        }
        catch (Exception ex)
        {
            GD.PushError($"WebAccountDock: Failed to load token: {ex.Message}");
        }
    }

    private async void OnLoginPressed()
    {
        string email = _emailEdit.Text.Trim();
        string password = _passwordEdit.Text;

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            _statusLabel.Text = "Email and password required";
            _statusLabel.AddThemeColorOverride("font_color", Colors.Red);
            return;
        }

        _loginBtn.Disabled = true;
        _statusLabel.Text = "Logging in...";
        _statusLabel.AddThemeColorOverride("font_color", Colors.Yellow);

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.Add("User-Agent", $"GoScriptBuild Creator {Globals.AppVersion}");

            var payload = new { username = email, password };
            string json = JsonSerializer.Serialize(payload);
            var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

            string url = BrandConfig.ApiEndpoint + "api/auth/login";
            using var response = await client.PostAsync(url, content);
            string respJson = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                var err = JsonSerializer.Deserialize(respJson, WebAuthJsonContext.Default.ApiError);
                _statusLabel.Text = err?.Error ?? $"Login failed ({response.StatusCode})";
                _statusLabel.AddThemeColorOverride("font_color", Colors.Red);
                return;
            }

            var data = JsonSerializer.Deserialize(respJson, WebAuthJsonContext.Default.AuthResponse);
            if (data?.Token == null)
            {
                _statusLabel.Text = "Invalid server response";
                _statusLabel.AddThemeColorOverride("font_color", Colors.Red);
                return;
            }

            SaveToken(data.Token);
            GoScriptBuildCreatorAPI.SetToken(data.Token);
            await RefreshUserInfoAsync(data.Token);

            _statusLabel.Text = "Logged in!";
            _statusLabel.AddThemeColorOverride("font_color", Colors.Green);
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _statusLabel.AddThemeColorOverride("font_color", Colors.Red);
        }
        finally
        {
            _loginBtn.Disabled = false;
        }
    }

    private void OnLogoutPressed()
    {
        ClearToken();
        GoScriptBuildCreatorAPI.SetToken(null);
        _loggedInPanel.Visible = false;
        _emailEdit.Visible = true;
        _passwordEdit.Visible = true;
        _loginBtn.Visible = true;
        _statusLabel.Text = "Logged out";
        _statusLabel.AddThemeColorOverride("font_color", Colors.Gray);
    }

    private async Task RefreshUserInfoAsync(string token)
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.Add("Authorization", $"Bearer {token}");
            client.DefaultRequestHeaders.Add("User-Agent", $"GoScriptBuild Creator {Globals.AppVersion}");

            string url = BrandConfig.ApiEndpoint + "api/auth/me";
            using var response = await client.GetAsync(url);
            if (!response.IsSuccessStatusCode) return;

            string json = await response.Content.ReadAsStringAsync();
            var data = JsonSerializer.Deserialize(json, WebAuthJsonContext.Default.MeResponse);
            if (data?.User == null) return;

            _usernameLabel.Text = $"@{data.User.Username}";
            _coinsLabel.Text = $"Coins: {data.User.GsbCoins:N0}";
            _bucksLabel.Text = $"Bucks: {data.User.GsbBucks:N0}";
            _loggedInPanel.Visible = true;
            _emailEdit.Visible = false;
            _passwordEdit.Visible = false;
            _loginBtn.Visible = false;
        }
        catch { }
    }

    private static void SaveToken(string token)
    {
        try
        {
            string path = ProjectSettings.GlobalizePath(AuthFile);
            string dir = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(dir);
            File.WriteAllText(path, $"token={token}\n");
        }
        catch (Exception ex) { GD.PushError($"WebAccountDock: Save token failed: {ex.Message}"); }
    }

    private static string? ParseToken(string content)
    {
        foreach (var line in content.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith("token=", StringComparison.OrdinalIgnoreCase))
                return line["token=".Length..].Trim();
        }
        return null;
    }

    private static void ClearToken()
    {
        try
        {
            string path = ProjectSettings.GlobalizePath(AuthFile);
            if (File.Exists(path)) File.Delete(path);
        }
        catch { }
    }
}

internal sealed partial class AuthResponse
{
    [JsonPropertyName("user")]
    public UserInfo? User { get; set; }
    [JsonPropertyName("token")]
    public string? Token { get; set; }
}

internal sealed partial class UserInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;
    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;
    [JsonPropertyName("gsb_coins")]
    public int GsbCoins { get; set; }
    [JsonPropertyName("gsb_bucks")]
    public int GsbBucks { get; set; }
}

internal sealed partial class MeResponse
{
    [JsonPropertyName("user")]
    public UserInfo? User { get; set; }
}

internal sealed partial class ApiError
{
    [JsonPropertyName("error")]
    public string? Error { get; set; }
}

[JsonSerializable(typeof(AuthResponse))]
[JsonSerializable(typeof(UserInfo))]
[JsonSerializable(typeof(MeResponse))]
[JsonSerializable(typeof(ApiError))]
internal partial class WebAuthJsonContext : JsonSerializerContext { }