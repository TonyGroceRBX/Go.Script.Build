// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Shared.AssetLoaders;
using GoScriptBuild.Shared;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using HttpClient = System.Net.Http.HttpClient;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace GoScriptBuild.Shared;

/// <summary>
/// Hybrid asset resolver supporting both local paths (local://, res://, disk paths) and numeric website asset IDs.
/// For numeric IDs, checks user://cache/assets/<id> first, then downloads from website API.
/// </summary>
public static partial class AssetResolver
{
    private const string CacheDir = "user://cache/assets/";
    private static readonly string WebsiteApiEndpoint = BrandConfig.MainEndpoint + "api/";
    private static readonly HttpClient _httpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    /// <summary>
    /// Resolves an asset URI to a local file path (for loading via AssetLoader).
    /// Supports: local://..., res://..., absolute disk paths, numeric IDs ("1042", "gsb://asset/1042").
    /// </summary>
    /// <param name="uri">Asset URI or numeric ID string.</param>
    /// <param name="resourceType">Expected resource type for cache validation.</param>
    /// <returns>Local file path to the asset (gzipped .gsb asset file), or null if failed.</returns>
    public static async Task<string?> ResolveAssetPathAsync(string uri, ResourceType resourceType)
    {
        if (string.IsNullOrWhiteSpace(uri)) return null;

        // Local / Godot paths → pass through
        if (uri.StartsWith("local://", StringComparison.OrdinalIgnoreCase) ||
            uri.StartsWith("res://", StringComparison.OrdinalIgnoreCase) ||
            Path.IsPathRooted(uri))
        {
            return uri;
        }

        // Numeric ID (e.g., "1042" or "gsb://asset/1042")
        if (uint.TryParse(uri.Trim(), out uint assetId) ||
            (uri.StartsWith("gsb://asset/", StringComparison.OrdinalIgnoreCase) && uint.TryParse(uri["gsb://asset/".Length..], out assetId)))
        {
            return await GetCachedOrDownloadAsync(assetId, resourceType);
        }

        return null;
    }

    /// <summary>
    /// Gets the cached asset path or downloads from website.
    /// </summary>
    private static async Task<string?> GetCachedOrDownloadAsync(uint assetId, ResourceType resourceType)
    {
        string cacheDir = ProjectSettings.GlobalizePath(CacheDir);
        Directory.CreateDirectory(cacheDir);
        string cachePath = Path.Combine(cacheDir, $"{assetId}.gsb");

        // Check local cache first
        if (File.Exists(cachePath))
        {
            return cachePath;
        }

        // Download from website
        try
        {
            string url = $"{WebsiteApiEndpoint}assets/{assetId}";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("User-Agent", $"GoScriptBuild Client {Globals.AppVersion}");

            using var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                GD.PushError($"AssetResolver: Failed to download asset {assetId} ({response.StatusCode})");
                return null;
            }

            byte[] gzipped = await response.Content.ReadAsByteArrayAsync();
            await File.WriteAllBytesAsync(cachePath, gzipped);
            return cachePath;
        }
        catch (Exception ex)
        {
            GD.PushError($"AssetResolver: Exception downloading asset {assetId}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Downloads asset metadata (name, type, SHA256, etc.).
    /// </summary>
    public static async Task<AssetMeta?> GetAssetMetaAsync(uint assetId)
    {
        try
        {
            string url = $"{WebsiteApiEndpoint}assets/{assetId}/meta";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("User-Agent", $"GoScriptBuild Client {Globals.AppVersion}");

            using var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode) return null;

            string json = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize(json, AssetMetaJsonContext.Default.AssetMeta);
        }
        catch { return null; }
    }

    /// <summary>
    /// Clears the asset cache directory.
    /// </summary>
    public static void ClearCache()
    {
        string cacheDir = ProjectSettings.GlobalizePath(CacheDir);
        if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, true);
    }
}

/// <summary>
/// Asset metadata from /api/assets/:id/meta
/// </summary>
public sealed partial class AssetMeta
{
    [JsonPropertyName("asset")]
    public AssetInfo? Asset { get; set; }
}

public sealed partial class AssetInfo
{
    [JsonPropertyName("id")]
    public uint Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("asset_type")]
    public string AssetType { get; set; } = string.Empty;

    [JsonPropertyName("price_coins")]
    public int? PriceCoins { get; set; }

    [JsonPropertyName("price_bucks")]
    public int? PriceBucks { get; set; }

    [JsonPropertyName("sha256_hash")]
    public string Sha256Hash { get; set; } = string.Empty;

    [JsonPropertyName("creator_id")]
    public string CreatorId { get; set; } = string.Empty;

    [JsonPropertyName("creator_name")]
    public string CreatorName { get; set; } = string.Empty;

    [JsonPropertyName("sales")]
    public int Sales { get; set; }
}

[JsonSerializable(typeof(AssetMeta))]
[JsonSerializable(typeof(AssetInfo))]
internal partial class AssetMetaJsonContext : JsonSerializerContext { }