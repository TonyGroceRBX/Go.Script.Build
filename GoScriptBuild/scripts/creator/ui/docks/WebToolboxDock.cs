// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Shared;
using GoScriptBuild.Creator.Utils;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace GoScriptBuild.Creator.UI.Docks;

/// <summary>
/// Web Toolbox dock - shows user's published creations (places & assets) and catalog items.
/// Allows spawning assets directly into the workspace by clicking.
/// </summary>
[Tool]
public partial class WebToolboxDock : Control
{
    private const string WebApiBase = "api/";
    private static readonly System.Net.Http.HttpClient _httpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    private TabContainer _tabs = null!;
    private Tree _myCreationsTree = null!;
    private Tree _catalogTree = null!;
    private LineEdit _catalogSearch = null!;
    private OptionButton _catalogTypeFilter = null!;
    private Button _refreshBtn = null!;
    private Label _statusLabel = null!;

    public override void _Ready()
    {
        _tabs = GetNode<TabContainer>("%Tabs");
        _myCreationsTree = GetNode<Tree>("%MyCreationsTree");
        _catalogTree = GetNode<Tree>("%CatalogTree");
        _catalogSearch = GetNode<LineEdit>("%CatalogSearch");
        _catalogTypeFilter = GetNode<OptionButton>("%CatalogTypeFilter");
        _refreshBtn = GetNode<Button>("%RefreshBtn");
        _statusLabel = GetNode<Label>("%StatusLabel");

        SetupTrees();
        _refreshBtn.Pressed += OnRefreshPressed;
        _catalogSearch.TextChanged += _ => _ = LoadCatalogAsync();
        _catalogTypeFilter.ItemSelected += _ => _ = LoadCatalogAsync();

        _ = LoadMyCreationsAsync();
        _ = LoadCatalogAsync();
    }

    private void SetupTrees()
    {
        foreach (var tree in new[] { _myCreationsTree, _catalogTree })
        {
            tree.HideRoot = true;
            tree.HideFolding = true;
            tree.SelectMode = Tree.SelectModeEnum.Row;
            tree.ItemActivated += OnItemActivated;
            tree.Columns.Clear();
            tree.AddColumn("Name");
            tree.AddColumn("Type");
            tree.AddColumn("ID");
            tree.SetColumnExpandRatio(0, 3);
            tree.SetColumnExpandRatio(1, 1);
            tree.SetColumnExpandRatio(2, 1);
        }
    }

    private async void OnRefreshPressed()
    {
        await LoadMyCreationsAsync();
        await LoadCatalogAsync();
    }

    private async Task LoadMyCreationsAsync()
    {
        _statusLabel.Text = "Loading your creations...";
        try
        {
            string token = GoScriptBuildCreatorAPI.Token;
            if (string.IsNullOrWhiteSpace(token))
            {
                _statusLabel.Text = "Log in via Web Account dock first";
                return;
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, BrandConfig.ApiEndpoint + "api/creator/my-creations");
            request.Headers.Add("Authorization", $"Bearer {token}");
            request.Headers.Add("User-Agent", $"GoScriptBuild Creator {Globals.AppVersion}");

            using var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                _statusLabel.Text = "Failed to load (check login)";
                return;
            }

            string json = await response.Content.ReadAsStringAsync();
            var data = JsonSerializer.Deserialize(json, ToolboxJsonContext.Default.MyCreationsResponse);

            _myCreationsTree.Clear();
            var root = _myCreationsTree.CreateItem();
            root.SetText(0, "Places");
            root.SetCustomColor(0, new Color(0.4f, 0.8f, 1f));

            if (data?.Places != null)
            {
                foreach (var p in data.Places)
                {
                    var item = _myCreationsTree.CreateItem(root);
                    item.SetText(0, p.Title);
                    item.SetText(1, "Place");
                    item.SetText(2, $"#{p.Id}");
                    item.SetMetadata(0, ("place", p.Id));
                }
            }

            var assetRoot = _myCreationsTree.CreateItem();
            assetRoot.SetText(0, "Assets");
            assetRoot.SetCustomColor(0, new Color(1f, 0.7f, 0.3f));

            if (data?.Assets != null)
            {
                foreach (var a in data.Assets)
                {
                    var item = _myCreationsTree.CreateItem(assetRoot);
                    item.SetText(0, a.Name);
                    item.SetText(1, a.AssetType);
                    item.SetText(2, $"#{a.Id}");
                    item.SetMetadata(0, ("asset", a.Id));
                }
            }

            _statusLabel.Text = $"Loaded {data?.Places?.Count ?? 0} places, {data?.Assets?.Count ?? 0} assets";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
        }
    }

    private async Task LoadCatalogAsync()
    {
        _statusLabel.Text = "Loading catalog...";
        try
        {
            string token = GoScriptBuildCreatorAPI.Token;
            string type = _catalogTypeFilter.GetItemText(_catalogTypeFilter.Selected);
            string search = _catalogSearch.Text.Trim();

            var query = new List<string>();
            if (type != "All") query.Add($"type={Uri.EscapeDataString(type)}");
            if (search.Length > 0) query.Add($"q={Uri.EscapeDataString(search)}");
            query.Add("limit=100");

            string url = BrandConfig.ApiEndpoint + "api/catalog?" + string.Join("&", query);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrWhiteSpace(token))
                request.Headers.Add("Authorization", $"Bearer {token}");
            request.Headers.Add("User-Agent", $"GoScriptBuild Creator {Globals.AppVersion}");

            using var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                _statusLabel.Text = "Failed to load catalog";
                return;
            }

            string json = await response.Content.ReadAsStringAsync();
            var data = JsonSerializer.Deserialize(json, ToolboxJsonContext.Default.CatalogResponse);

            _catalogTree.Clear();
            var root = _catalogTree.CreateItem();
            root.SetText(0, "Catalog");
            root.SetCustomColor(0, new Color(0.4f, 0.8f, 1f));

            if (data?.Items != null)
            {
                foreach (var a in data.Items)
                {
                    var item = _catalogTree.CreateItem(root);
                    item.SetText(0, a.Name);
                    item.SetText(1, a.AssetType);
                    item.SetText(2, $"#{a.Id}");
                    item.SetMetadata(0, ("catalog_asset", a.Id, a.AssetType));
                }
            }

            _statusLabel.Text = $"Loaded {data?.Items?.Count ?? 0} catalog items";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
        }
    }

    private void OnItemActivated(long itemId)
    {
        var tree = _tabs.CurrentTab == 0 ? _myCreationsTree : _catalogTree;
        var item = tree.GetItemById((ulong)itemId);
        if (item == null) return;

        var meta = item.GetMetadata(0);
        if (meta is not (string type, uint id, string assetType) &&
            meta is not (string t, uint i)) return;

        if (type == "place")
        {
            SpawnPlace(id);
        }
        else if (type == "asset" || type == "catalog_asset")
        {
            SpawnAsset(id, assetType);
        }
    }

    private async void SpawnPlace(uint placeId)
    {
        _statusLabel.Text = $"Loading place #{placeId}...";
        try
        {
            string token = GoScriptBuildCreatorAPI.Token;
            if (string.IsNullOrWhiteSpace(token)) { _statusLabel.Text = "Not logged in"; return; }

            // Download place .gsb file
            string url = $"{BrandConfig.ApiEndpoint}api/assets/{placeId}";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("Authorization", $"Bearer {token}");
            request.Headers.Add("User-Agent", $"GoScriptBuild Creator {Globals.AppVersion}");

            using var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode) { _statusLabel.Text = "Failed to download place"; return; }

            byte[] gzipped = await response.Content.ReadAsByteArrayAsync();

            // Save to temp file and load via PackedFormat
            string tempPath = Path.Combine(ProjectSettings.GlobalizePath("user://"), $"temp_place_{placeId}.gsb");
            await File.WriteAllBytesAsync(tempPath, gzipped);

            // Use CreatorService to open the world
            var creatorService = GoScriptBuild.Datamodel.Services.CreatorService.Instance;
            if (creatorService != null)
            {
                creatorService.OpenWorld(tempPath);
                _statusLabel.Text = $"Opened place #{placeId}";
            }
            else
            {
                _statusLabel.Text = "Creator session not active";
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
        }
    }

    private async void SpawnAsset(uint assetId, string assetType)
    {
        _statusLabel.Text = $"Loading asset #{assetId}...";
        try
        {
            string token = GoScriptBuildCreatorAPI.Token;
            string url = $"{BrandConfig.ApiEndpoint}api/assets/{assetId}";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrWhiteSpace(token)) request.Headers.Add("Authorization", $"Bearer {token}");
            request.Headers.Add("User-Agent", $"GoScriptBuild Creator {Globals.AppVersion}");

            using var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode) { _statusLabel.Text = "Failed to download asset"; return; }

            byte[] gzipped = await response.Content.ReadAsByteArrayAsync();

            // Save to temp file
            string tempPath = Path.Combine(ProjectSettings.GlobalizePath("user://"), $"temp_asset_{assetId}.gsb");
            await File.WriteAllBytesAsync(tempPath, gzipped);

            // Use InsertService to spawn based on asset type
            var insertService = GoScriptBuild.Datamodel.Services.InsertService.Singleton;
            if (insertService != null)
            {
                await insertService.InsertAssetFromFileAsync(assetId, assetType, tempPath);
                _statusLabel.Text = $"Spawned asset #{assetId}";
            }
            else
            {
                _statusLabel.Text = "InsertService not available";
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Error: {ex.Message}";
        }
    }
}

// Response types
internal sealed partial class MyCreationsResponse
{
    [JsonPropertyName("places")]
    public List<MyPlace>? Places { get; set; }
    [JsonPropertyName("assets")]
    public List<MyAsset>? Assets { get; set; }
}

internal sealed partial class MyPlace
{
    [JsonPropertyName("id")]
    public uint Id { get; set; }
    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;
    [JsonPropertyName("genre")]
    public string Genre { get; set; } = string.Empty;
}

internal sealed partial class MyAsset
{
    [JsonPropertyName("id")]
    public uint Id { get; set; }
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
    [JsonPropertyName("asset_type")]
    public string AssetType { get; set; } = string.Empty;
}

internal sealed partial class CatalogResponse
{
    [JsonPropertyName("items")]
    public List<CatalogItem>? Items { get; set; }
}

internal sealed partial class CatalogItem
{
    [JsonPropertyName("id")]
    public uint Id { get; set; }
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
    [JsonPropertyName("asset_type")]
    public string AssetType { get; set; } = string.Empty;
    [JsonPropertyName("price_coins")]
    public int? PriceCoins { get; set; }
    [JsonPropertyName("price_bucks")]
    public int? PriceBucks { get; set; }
    [JsonPropertyName("creator_name")]
    public string CreatorName { get; set; } = string.Empty;
}

[JsonSerializable(typeof(MyCreationsResponse))]
[JsonSerializable(typeof(MyPlace))]
[JsonSerializable(typeof(MyAsset))]
[JsonSerializable(typeof(CatalogResponse))]
[JsonSerializable(typeof(CatalogItem))]
internal partial class ToolboxJsonContext : JsonSerializerContext { }