// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Shared;
using GoScriptBuild.Creator.Utils;
using GoScriptBuild.Client.WebAPI;
using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using HttpClient = System.Net.Http.HttpClient;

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
    private LineEdit _totpEdit = null!;
    private Button _loginBtn = null!;
    private Button _browserLoginBtn = null!;
    private int _deviceFlowGeneration;
    private Button _logoutBtn = null!;
    private Label _statusLabel = null!;
    private PanelContainer _loggedInPanel = null!;
    private Label _usernameLabel = null!;
    private Label _coinsLabel = null!;
    private Label _bucksLabel = null!;

    public override void _Ready()
    {
        var scroll = new ScrollContainer();
        scroll.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(scroll);
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(column);
        column.AddChild(new Label { Text = "Website Account" });
        _emailEdit = new LineEdit { PlaceholderText = "Username or email" };
        _passwordEdit = new LineEdit { PlaceholderText = "Password", Secret = true };
        _totpEdit = new LineEdit { PlaceholderText = "Authenticator code (if enabled)", MaxLength = 6 };
        _loginBtn = new Button { Text = "Sign In" };
        _browserLoginBtn = new Button { Text = "Sign in with browser…", TooltipText = "Approve this app in your browser using your existing website session" };
        _logoutBtn = new Button { Text = "Sign Out" };
        _statusLabel = new Label { Text = "Local editing is available without signing in.", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _loggedInPanel = new PanelContainer { Visible = false };
        var account = new VBoxContainer();
        _loggedInPanel.AddChild(account);
        _usernameLabel = new Label();
        _coinsLabel = new Label();
        _bucksLabel = new Label();
        account.AddChild(_usernameLabel);
        account.AddChild(_coinsLabel);
        account.AddChild(_bucksLabel);
        account.AddChild(_logoutBtn);
        column.AddChild(_emailEdit);
        column.AddChild(_passwordEdit);
        column.AddChild(_totpEdit);
        column.AddChild(_loginBtn);
        column.AddChild(_browserLoginBtn);
        column.AddChild(_loggedInPanel);
        column.AddChild(_statusLabel);

        _loginBtn.Pressed += OnLoginPressed;
        _browserLoginBtn.Pressed += OnBrowserLoginPressed;
        _logoutBtn.Pressed += OnLogoutPressed;

        LoadSavedToken();
    }

    private void LoadSavedToken()
    {
        try
        {
            if (SiteAccount.Load())
            {
                GoScriptBuildCreatorAPI.SetToken(SiteAccount.Token);
                _ = RefreshUserInfoAsync(SiteAccount.Token);
                return;
            }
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
        int generation = ++_deviceFlowGeneration;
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

            var payload = new { username = email, password, totp = _totpEdit.Text.Trim() };
            string json = JsonSerializer.Serialize(payload);
            var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

            string url = BrandConfig.ApiEndpoint + "api/auth/login";
            using var response = await client.PostAsync(url, content);
            string respJson = await response.Content.ReadAsStringAsync();
            if (!IsInstanceValid(this) || generation != _deviceFlowGeneration) return;

            if (!response.IsSuccessStatusCode)
            {
                var err = JsonSerializer.Deserialize(respJson, WebAuthJsonContext.Default.ApiError);
                _statusLabel.Text = err?.TotpRequired == true ? "Enter your authenticator code and sign in again." : err?.Error ?? $"Login failed ({response.StatusCode})";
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

            SiteAccount.SetToken(data.Token, data.User?.Username ?? email);
            ClearToken();
            GoScriptBuildCreatorAPI.SetToken(data.Token);
            await RefreshUserInfoAsync(data.Token);
            if (IsInstanceValid(this)) { _passwordEdit.Text = ""; _totpEdit.Text = ""; }
        }
        catch (Exception ex)
        {
            if (IsInstanceValid(this))
            {
                _statusLabel.Text = $"Error: {ex.Message}";
                _statusLabel.AddThemeColorOverride("font_color", Colors.Red);
            }
        }
        finally
        {
            if (IsInstanceValid(this)) _loginBtn.Disabled = false;
        }
    }

    private void OnLogoutPressed()
    {
        _deviceFlowGeneration++;
        ClearToken();
        SiteAccount.SignOut();
        GoScriptBuildCreatorAPI.SetToken(null);
        _loggedInPanel.Visible = false;
        _emailEdit.Visible = true;
        _passwordEdit.Visible = true;
        _totpEdit.Visible = true;
        _loginBtn.Visible = true;
        _browserLoginBtn.Visible = true;
        _statusLabel.Text = "Logged out";
        _statusLabel.AddThemeColorOverride("font_color", Colors.Gray);
    }


    private async void OnBrowserLoginPressed()
    {
        int generation = ++_deviceFlowGeneration;
        bool stale() => !IsInstanceValid(this) || generation != _deviceFlowGeneration;
        _browserLoginBtn.Disabled = true;
        _loginBtn.Disabled = true;
        _statusLabel.Text = "Contacting goscriptbuild.com...";
        _statusLabel.AddThemeColorOverride("font_color", Colors.Yellow);
        try
        {
            SiteAccount.DeviceAuthInfo? info = await SiteAccount.BeginDeviceSignInAsync();
            if (stale()) return;
            if (info == null)
            {
                _statusLabel.Text = "Could not start browser sign-in. Check your connection and try again.";
                _statusLabel.AddThemeColorOverride("font_color", Colors.Red);
                return;
            }
            string url = string.IsNullOrEmpty(info.VerificationUriComplete) ? info.VerificationUri : info.VerificationUriComplete;
            _statusLabel.Text = $"Approve code {info.UserCode} in your browser to finish signing in.";
            OS.ShellOpen(url);
            DateTime deadline = DateTime.UtcNow.AddSeconds(info.ExpiresIn);
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(info.Interval * 1000);
                if (stale()) return;
                SiteAccount.DevicePollResult result = await SiteAccount.PollDeviceSignInAsync(info);
                if (stale()) return;
                switch (result.Status)
                {
                    case SiteAccount.DevicePollStatus.Approved:
                        SiteAccount.SetToken(result.Token!, result.Username ?? "");
                        ClearToken();
                        GoScriptBuildCreatorAPI.SetToken(SiteAccount.Token);
                        await RefreshUserInfoAsync(SiteAccount.Token);
                        return;
                    case SiteAccount.DevicePollStatus.Denied:
                        _statusLabel.Text = "Sign-in request was denied in the browser.";
                        _statusLabel.AddThemeColorOverride("font_color", Colors.Red);
                        return;
                    case SiteAccount.DevicePollStatus.Expired:
                        _statusLabel.Text = "That code expired. Click \"Sign in with browser\" to try again.";
                        _statusLabel.AddThemeColorOverride("font_color", Colors.Red);
                        return;
                    case SiteAccount.DevicePollStatus.Error:
                        _statusLabel.Text = "Sign-in failed: " + (result.Error ?? "unknown error");
                        _statusLabel.AddThemeColorOverride("font_color", Colors.Red);
                        return;
                    case SiteAccount.DevicePollStatus.SlowDown:
                        await Task.Delay(1000);
                        break;
                }
            }
            _statusLabel.Text = "That code expired. Click \"Sign in with browser\" to try again.";
            _statusLabel.AddThemeColorOverride("font_color", Colors.Red);
        }
        finally
        {
            if (!stale()) { _browserLoginBtn.Disabled = false; _loginBtn.Disabled = false; }
        }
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
            if (!response.IsSuccessStatusCode)
            {
                _statusLabel.Text = $"Account verification failed ({response.StatusCode}).";
                return;
            }

            string json = await response.Content.ReadAsStringAsync();
            var data = JsonSerializer.Deserialize(json, WebAuthJsonContext.Default.MeResponse);
            if (GoScriptBuildCreatorAPI.Token != token) return;
            if (data?.User == null)
            {
                OnLogoutPressed();
                _statusLabel.Text = "Session expired. Sign in again.";
                return;
            }
            SiteAccount.SetToken(token, data.User.Username);
            ClearToken();
            await GoScriptBuildCreatorAPI.LoginWithToken(token);
            if (!IsInstanceValid(this) || GoScriptBuildCreatorAPI.Token != token) return;

            _usernameLabel.Text = $"@{data.User.Username}";
            _coinsLabel.Text = $"Coins: {data.User.GsbCoins:N0}";
            _bucksLabel.Text = $"Bucks: {data.User.GsbBucks:N0}";
            _loggedInPanel.Visible = true;
            _emailEdit.Visible = false;
            _passwordEdit.Visible = false;
            _totpEdit.Visible = false;
            _loginBtn.Visible = false;
            _browserLoginBtn.Visible = false;
            _statusLabel.Text = GoScriptBuildCreatorAPI.IsUserAuthenticated ? "Signed in and verified." : "Account loaded; verification unavailable. Local editing remains available.";
        }
        catch { if (IsInstanceValid(this)) _statusLabel.Text = "Website unavailable. Saved sign-in is retained for retry; local editing remains available."; }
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
    [JsonPropertyName("totp_required")]
    public bool TotpRequired { get; set; }
}

[JsonSerializable(typeof(AuthResponse))]
[JsonSerializable(typeof(UserInfo))]
[JsonSerializable(typeof(MeResponse))]
[JsonSerializable(typeof(ApiError))]
internal partial class WebAuthJsonContext : JsonSerializerContext { }
