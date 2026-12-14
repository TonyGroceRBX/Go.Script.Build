// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Creator.Utils;
using GoScriptBuild.Shared;
using System;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using HttpClient = System.Net.Http.HttpClient;

namespace GoScriptBuild.Creator.UI.Popups;

/// <summary>Publish UI: listing metadata only. Worlds stay on the creator's own server.</summary>
[Tool]
public partial class WebPublishUi : Control
{
    private LineEdit _title = null!;
    private TextEdit _description = null!;
    private LineEdit _genre = null!;
    private LineEdit _address = null!;
    private SpinBox _port = null!;
    private SpinBox _maxPlayers = null!;
    private LineEdit _placeId = null!;
    private LineEdit _thumbnail = null!;
    private Button _publish = null!;
    private Label _status = null!;

    /// <summary>Set before the node enters the tree so the form opens on the chosen place.</summary>
    public string PrefillPlaceId = "";
    public string PrefillTitle = "";

    /// <summary>Raised after the site accepted the listing, so the list can refresh.</summary>
    public event Action? ListingPublished;

    public override void _Ready()
    {
        // The window is native (project setting embed_subwindows=false), so it sizes itself
        // from its content. Without a minimum the window opened 1 px tall and the form was
        // invisible, which is what made Publish Listing look broken.
        CustomMinimumSize = new Vector2(520, 600);

        var root = new VBoxContainer();
        root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(root);

        // A visible Close button and Esc both work even when the form cannot build.
        var header = new HBoxContainer();
        root.AddChild(header);
        header.AddChild(new Label { Text = "Publish Place Listing", SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var close = new Button { Text = "Close", TooltipText = "Close this window (Esc)" };
        close.Pressed += CloseWindow;
        header.AddChild(close);

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        root.AddChild(scroll);
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(column);
        column.AddChild(new Label
        {
            Text = "Only metadata and an optional thumbnail are sent. Host your world on your own game server.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        });
        _title = new LineEdit { PlaceholderText = "Title", MaxLength = 80 };
        _description = new TextEdit { PlaceholderText = "Description", CustomMinimumSize = new Vector2(0, 100) };
        _genre = new LineEdit { PlaceholderText = "Genre", Text = "All", MaxLength = 40 };
        _address = new LineEdit { PlaceholderText = "Public IP or hostname" };
        _port = new SpinBox { MinValue = 1, MaxValue = 65535, Step = 1, Value = 24221, Prefix = "Port " };
        _maxPlayers = new SpinBox { MinValue = 1, MaxValue = 500, Step = 1, Value = 50, Prefix = "Players " };
        _placeId = new LineEdit { PlaceholderText = "Place ID to update (blank for new)", Text = PrefillPlaceId };
        if (PrefillTitle.Length > 0) _title.Text = PrefillTitle;
        _thumbnail = new LineEdit { PlaceholderText = "Optional PNG/JPG/WebP thumbnail path" };
        _publish = new Button { Text = "Publish Metadata" };
        _status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        column.AddChild(_title);
        column.AddChild(_description);
        column.AddChild(_genre);
        column.AddChild(_address);
        column.AddChild(_port);
        column.AddChild(_maxPlayers);
        column.AddChild(_placeId);
        column.AddChild(_thumbnail);
        column.AddChild(_publish);
        column.AddChild(_status);
        _publish.Pressed += PublishListing;

        var cancel = new Button { Text = "Cancel" };
        cancel.Pressed += CloseWindow;
        column.AddChild(cancel);
    }

    private void CloseWindow()
    {
        if (GetParent() is Window window) window.QueueFree();
        else QueueFree();
    }

    public override void _Input(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
        {
            CloseWindow();
            GetViewport().SetInputAsHandled();
        }
        base._Input(@event);
    }

    private async void PublishListing()
    {
        string token = GoScriptBuildCreatorAPI.Token;
        if (string.IsNullOrWhiteSpace(token))
        {
            _status.Text = "Sign in using the Account panel first.";
            return;
        }
        if (string.IsNullOrWhiteSpace(_title.Text) || string.IsNullOrWhiteSpace(_address.Text))
        {
            _status.Text = "Title and public server address are required.";
            return;
        }
        string existingId = _placeId.Text.Trim();
        if (existingId.Length > 0 && (!long.TryParse(existingId, out long id) || id <= 0 || id > 9007199254740991L))
        {
            _status.Text = "Place ID must be a positive integer.";
            return;
        }
        _publish.Disabled = true;
        _status.Text = "Publishing listing metadata...";
        try
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(_title.Text.Trim()), "title");
            form.Add(new StringContent(_description.Text), "description");
            form.Add(new StringContent(_genre.Text.Trim()), "genre");
            form.Add(new StringContent(_address.Text.Trim()), "address");
            form.Add(new StringContent(((int)_port.Value).ToString(CultureInfo.InvariantCulture)), "port");
            form.Add(new StringContent(((int)_maxPlayers.Value).ToString(CultureInfo.InvariantCulture)), "max_players");
            if (existingId.Length > 0) form.Add(new StringContent(existingId), "placeId");
            string thumbnailPath = _thumbnail.Text.Trim();
            if (thumbnailPath.Length > 0)
            {
                var info = new System.IO.FileInfo(ProjectSettings.GlobalizePath(thumbnailPath));
                if (!info.Exists || info.Length == 0 || info.Length > 1024 * 1024)
                {
                    _status.Text = "Thumbnail must exist and be 1 MB or smaller.";
                    return;
                }
                form.Add(new ByteArrayContent(await System.IO.File.ReadAllBytesAsync(info.FullName)), "thumbnail", info.Name);
            }
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.PostAsync(BrandConfig.ApiEndpoint + "api/places/listing", form);
            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            if (!IsInstanceValid(this)) return;
            var result = doc.RootElement;
            if (!response.IsSuccessStatusCode)
            {
                string message = result.TryGetProperty("error", out var error) ? error.GetString() ?? "" : "";
                if (message.Length > 0 && result.TryGetProperty("code", out var code) && code.GetString() == "totp_required")
                    message += "\nOpen " + BrandConfig.ApiEndpoint + "security in a browser, then try again.";
                _status.Text = message.Length > 0 ? message : $"Listing failed ({response.StatusCode}).";
                return;
            }
            if (result.TryGetProperty("id", out var publishedId)) _placeId.Text = publishedId.ToString();
            bool pending = result.TryGetProperty("status", out var status) && status.GetString() == "pending";
            _status.Text = pending
                ? $"Listing #{_placeId.Text} queued for thumbnail review. No world files were uploaded."
                : $"Listing #{_placeId.Text} published. Start your server with -place-id {_placeId.Text} for heartbeats.";
            ListingPublished?.Invoke();
        }
        catch (Exception ex)
        {
            if (IsInstanceValid(this)) _status.Text = "Listing could not be published: " + ex.Message;
        }
        finally
        {
            if (IsInstanceValid(this)) _publish.Disabled = false;
        }
    }
}
