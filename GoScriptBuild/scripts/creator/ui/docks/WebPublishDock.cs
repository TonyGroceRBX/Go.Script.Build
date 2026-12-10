// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Shared;
using GoScriptBuild.Creator.Utils;
using GoScriptBuild.Datamodel.Creator;
using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace GoScriptBuild.Creator.UI.Docks;

/// <summary>
/// Web Publish dock - publishes current place or selected asset to GoScriptBuild website.
/// Compresses with Zstd (matching server), uploads via /api/creator/publish.
/// </summary>
[Tool]
public partial class WebPublishDock : Control
{
    private OptionButton _kindSelect = null!;
    private LineEdit _titleEdit = null!;
    private LineEdit _descriptionEdit = null!;
    private OptionButton _assetTypeSelect = null!;
    private LineEdit _priceCoinsEdit = null!;
    private LineEdit _priceBucksEdit = null!;
    private CheckBox _publicCheck = null!;
    private Button _publishBtn = null!;
    private Label _statusLabel = null!;
    private ProgressBar _progressBar = null!;

    public override void _Ready()
    {
        _kindSelect = GetNode<OptionButton>("%KindSelect");
        _titleEdit = GetNode<LineEdit>("%TitleEdit");
        _descriptionEdit = GetNode<LineEdit>("%DescriptionEdit");
        _assetTypeSelect = GetNode<OptionButton>("%AssetTypeSelect");
        _priceCoinsEdit = GetNode<LineEdit>("%PriceCoinsEdit");
        _priceBucksEdit = GetNode<LineEdit>("%PriceBucksEdit");
        _publicCheck = GetNode<CheckBox>("%PublicCheck");
        _publishBtn = GetNode<Button>("%PublishBtn");
        _statusLabel = GetNode<Label>("%StatusLabel");
        _progressBar = GetNode<ProgressBar>("%ProgressBar");

        _kindSelect.ItemSelected += OnKindChanged;
        _publishBtn.Pressed += OnPublishPressed;

        UpdateVisibility();
    }

    private void OnKindChanged(long idx)
    {
        UpdateVisibility();
    }

    private void UpdateVisibility()
    {
        bool isAsset = _kindSelect.Selected == 1; // 0=Place, 1=Asset
        _assetTypeSelect.Visible = isAsset;
        _priceCoinsEdit.Visible = isAsset;
        _priceBucksEdit.Visible = isAsset;
        _publicCheck.Visible = isAsset;
    }

    private async void OnPublishPressed()
    {
        string token = GoScriptBuildCreatorAPI.Token;
        if (string.IsNullOrWhiteSpace(token))
        {
            _statusLabel.Text = "Log in via Web Account dock first";
            _statusLabel.AddThemeColorOverride("font_color", Colors.Red);
            return;
        }

        _publishBtn.Disabled = true;
        _progressBar.Visible = true;
        _progressBar.Value = 0;
        _statusLabel.Text = "Preparing...";
        _statusLabel.AddThemeColorOverride("font_color", Colors.Yellow);

        try
        {
            bool isAsset = _kindSelect.Selected == 1;
            string kind = isAsset ? "asset" : "place";
            string title = _titleEdit.Text.Trim();

            if (string.IsNullOrWhiteSpace(title))
            {
                _statusLabel.Text = "Title is required";
                return;
            }

            // Serialize current world/selection to bytes
            byte[] gzipped;
            if (isAsset)
            {
                gzipped = await SerializeSelectionAsync();
            }
            else
            {
                gzipped = await SerializePlaceAsync();
            }

            if (gzipped == null || gzipped.Length == 0)
            {
                _statusLabel.Text = "Nothing to publish (empty selection/world)";
                return;
            }

            // Check 2 MB compressed cap
            const long MAX_COMPRESSED = 2 * 1024 * 1024;
            if (gzipped.Length > MAX_COMPRESSED)
            {
                _statusLabel.Text = $"Compressed size {(gzipped.Length / 1048576.0):F2} MB exceeds 2 MB limit";
                return;
            }

            _statusLabel.Text = "Uploading...";
            _progressBar.Value = 50;

            // Upload via API
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
            client.DefaultRequestHeaders.Add("Authorization", $"Bearer {token}");
            client.DefaultRequestHeaders.Add("User-Agent", $"GoScriptBuild Creator {Globals.AppVersion}");

            var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(gzipped, 0, gzipped.Length), "file", $"{title}.gsb.gz");
            form.Add(new StringContent(kind), "kind");

            var meta = isAsset
                ? new { name = title, description = _descriptionEdit.Text.Trim(), asset_type = _assetTypeSelect.GetItemText(_assetTypeSelect.Selected), price_coins = ParseNullableInt(_priceCoinsEdit.Text), price_bucks = ParseNullableInt(_priceBucksEdit.Text), is_public = _publicCheck.ButtonPressed }
                : new { title, description = _descriptionEdit.Text.Trim() };

            form.Add(new StringContent(JsonSerializer.Serialize(meta)), "meta");

            string url = $"{Globals.ApiEndpoint}api/creator/publish";
            using var response = await client.PostAsync(url, form);
            _progressBar.Value = 90;

            string respJson = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                var err = JsonSerializer.Deserialize(respJson, PublishJsonContext.Default.ApiError);
                _statusLabel.Text = err?.Error ?? $"Upload failed ({response.StatusCode})";
                _statusLabel.AddThemeColorOverride("font_color", Colors.Red);
                return;
            }

            var data = JsonSerializer.Deserialize(respJson, PublishJsonContext.Default.PublishResponse);
            _progressBar.Value = 100;
            _statusLabel.Text = $"Published {kind} #{data?.Id} {(data?.Deduped == true ? "(deduped)" : "")}";
            _statusLabel.AddThemeColorOverride("font_color", Colors.Green);
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
            _statusLabel.AddThemeColorOverride("font_color", Colors.Red);
        }
        finally
        {
            _publishBtn.Disabled = false;
            _progressBar.Visible = false;
        }
    }

    private int? ParseNullableInt(string s)
    {
        if (int.TryParse(s.Trim(), out int v) && v > 0) return v;
        return null;
    }

    private async Task<byte[]> SerializePlaceAsync()
    {
        // Save current world to bytes using GoScriptBuildFormat (Zstd compressed)
        var world = World.Current;
        if (world == null) return [];

        return await Task.Run(() => GoScriptBuild.Formats.PolyFormat.SaveCompressedPlaceAsByte(world));
    }

    private async Task<byte[]> SerializeSelectionAsync()
    {
        // Serialize selected instances to a model format
        // For simplicity, use CreatorService's model export
        var creatorService = GoScriptBuild.Datamodel.Services.CreatorService.Instance;
        if (creatorService == null) return [];

        // Get selected objects from the workspace
        var selection = CreatorInterface.Selection?.SelectedObjects;
        if (selection == null || selection.Count == 0) return [];

        // Create a temporary world with just the selection
        var tempWorld = GoScriptBuildShared.LoadInstance<World>();
        foreach (var obj in selection)
        {
            var clone = obj.Duplicate() as Instance;
            if (clone != null)
            {
                clone.Parent = tempWorld.Workspace;
            }
        }

        return await Task.Run(() => GoScriptBuild.Formats.PolyFormat.SaveCompressedPlaceAsByte(tempWorld));
    }
}

internal sealed partial class PublishResponse
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = string.Empty;
    [JsonPropertyName("id")]
    public uint Id { get; set; }
    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = string.Empty;
    [JsonPropertyName("r2Key")]
    public string R2Key { get; set; } = string.Empty;
    [JsonPropertyName("deduped")]
    public bool Deduped { get; set; }
}

[JsonSerializable(typeof(PublishResponse))]
[JsonSerializable(typeof(ApiError))]
internal partial class PublishJsonContext : JsonSerializerContext { }