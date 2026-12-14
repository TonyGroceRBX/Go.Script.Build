// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using System;
using System.Threading.Tasks;
using HttpClient = System.Net.Http.HttpClient;

namespace GoScriptBuild.Shared;

/// <summary>
/// Loads app branding images from the website. The site owns the brand art, so no
/// Polytoria-derived image is used. The last good copy is cached in <c>user://brand</c>
/// so the menu still shows art when the network is down.
/// </summary>
public static class BrandImages
{
	private const string CacheDir = "user://brand";
	private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
	private static Texture2D? _logo;

	/// <summary>The last logo that loaded, or null before the first load.</summary>
	public static Texture2D? CachedLogo => _logo;

	/// <summary>Website logo as a texture, or null when the site and the cache both fail.</summary>
	public static async Task<Texture2D?> LogoAsync()
	{
		if (_logo != null) return _logo;

		string cachePath = $"{CacheDir}/icon.webp";
		byte[]? bytes = null;

		try
		{
			bytes = await Http.GetByteArrayAsync($"{BrandConfig.BrandImageEndpoint}/icon.webp");
			if (bytes.Length > 0)
			{
				TryWriteCache(ProjectSettings.GlobalizePath(CacheDir), cachePath, bytes);
			}
		}
		catch (Exception e)
		{
			GSB.Print("BrandImages: website logo failed (" + e.Message + "), using the cache.");
		}

		if (bytes == null || bytes.Length == 0)
		{
			string local = ProjectSettings.GlobalizePath(cachePath);
			if (!FileAccess.FileExists(cachePath)) return null;
			bytes = FileAccess.GetFileAsBytes(local);
		}

		if (bytes == null || bytes.Length == 0) return null;

		Image image = new();
		if (image.LoadWebpFromBuffer(bytes) != Error.Ok) return null;

		_logo = ImageTexture.CreateFromImage(image);
		return _logo;
	}

	private static void TryWriteCache(string dir, string resPath, byte[] bytes)
	{
		try
		{
			DirAccess.MakeDirRecursiveAbsolute(dir);
			using FileAccess file = FileAccess.Open(resPath, FileAccess.ModeFlags.Write);
			file?.StoreBuffer(bytes);
		}
		catch (Exception)
		{
			// A read-only user folder is not fatal: the texture is still returned.
		}
	}
}
