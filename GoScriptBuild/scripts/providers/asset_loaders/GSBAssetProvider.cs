// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
#if CREATOR
using GoScriptBuild.Creator.Utils;
#endif
using GoScriptBuild.Shared;
using GoScriptBuild.Shared.AssetLoaders;
using GoScriptBuild.Datamodel;
using System;
using System.IO;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using GodotMesh = Godot.Mesh;

namespace GoScriptBuild.Providers.AssetLoaders;

public class GSBAssetProvider : IAssetProvider
{
	private static readonly string RootUrl = Globals.ApiEndpoint + "v1/assets/";
	private static readonly string ServeURL = RootUrl + "serve/";
	private readonly GSBHttpClient _client = new();

	public async Task<CacheItem> LoadResource(CacheItem item)
	{
		byte[] buffer;
		if (!string.IsNullOrWhiteSpace(item.LocalFilePath))
		{
			World world = World.Current ?? throw new InvalidOperationException("No active world for local asset loading.");
			if (item.LocalFilePath.StartsWith("res://", StringComparison.OrdinalIgnoreCase))
			{
				// Built-in textures (the default guest shirt, pants and hat) ship inside the
				// program. Read them here: the server cannot serve a res:// path, so sending
				// them over the network left every guest without clothing.
				if (item.LocalFilePath is "res://assets/textures/client/character/default_shirt.png" or "res://assets/textures/client/character/default_pants.png")
				{
					item.Resource = GD.Load<Texture2D>(item.LocalFilePath);
					item.DirectURL = item.LocalFilePath;
					return item;
				}
				buffer = Godot.FileAccess.GetFileAsBytes(item.LocalFilePath)
					?? throw new InvalidOperationException($"Bundled asset '{item.LocalFilePath}' was not found.");
			}
			else if (world.SessionType == World.SessionTypeEnum.Creator || world.Network.IsServer)
			{
				buffer = world.IO.ReadBytesFromPath(item.LocalFilePath)
					?? throw new InvalidOperationException($"Local project asset '{item.LocalFilePath}' was not found.");
			}
			else
			{
				buffer = await GoScriptBuild.Projects.LocalPackRead.Fetch(item.LocalFilePath, world.Network.ConnectedAddress + ":" + world.Network.CurrentPort, have => world.Network.DownloadLocalAssetAsync(item.LocalFilePath, have)); // GSB: local test pack, else our copy on disk, else a few at a time
			}
			item.DirectURL = "local://" + item.LocalFilePath;
		}
		else
		{
			// LAN / dedicated players sign in with their website account, so load their hats and
			// clothes from the site by id. If there is no connection the load fails quietly below.
#if CREATOR
			if (GoScriptBuildCreatorAPI.Token.Length == 0) _client.DefaultRequestHeaders.Remove("Authorization");
			else _client.DefaultRequestHeaders["Authorization"] = "Bearer " + GoScriptBuildCreatorAPI.Token;
#endif

			// Local-first: a downloaded catalog file on disk is used if present; the site is only contacted once per asset.
			string? cachePath = KeepsOnDisk(item.Type) ? CachePathFor(item) : null;
			if (cachePath != null && File.Exists(cachePath))
			{
				buffer = await File.ReadAllBytesAsync(cachePath);
				item.DirectURL = "cache://" + Path.GetFileName(cachePath);
			}
			else
			{
				string url = GetAssetServeURL(item.ID, item.Type);
				ServeResponse response = await _client.GetFromJsonAsync(url, ServeResponseGenerationContext.Default.ServeResponse);
				var download = new Uri(new Uri(url), response.Url);
				if (!AllowedDownload(new Uri(url), download)) throw new InvalidOperationException("Expected HTTPS asset delivery");
				// Signed CDN links must never receive a site bearer token.
				var transport = download.Authority == new Uri(url).Authority ? _client : new GSBHttpClient();
				buffer = await transport.GetByteArrayAsync(download.AbsoluteUri);
				item.DirectURL = response.Url;
				buffer = MaybeGunzip(buffer);
				if (cachePath != null) TryWriteCache(cachePath, buffer);
			}
		}

		item.SizeBytes = buffer.LongLength;

		CacheItem result;
		switch (item.Type)
		{
			case ResourceType.Mesh:
				result = await LoadMesh(item, buffer);
				break;
			case ResourceType.Audio:
				{
					string extension = !string.IsNullOrWhiteSpace(item.LocalFilePath) ? item.LocalFilePath.GetExtension().ToLowerInvariant() : SniffAudio(buffer);
					item.Resource = extension switch
					{
						"ogg" => AudioStreamOggVorbis.LoadFromBuffer(buffer),
						"wav" => AudioStreamWav.LoadFromBuffer(buffer),
						_ => new AudioStreamMP3() { Data = buffer }
					};
					result = item;
					break;
				}
			case ResourceType.Asset:
			case ResourceType.Decal:
			case ResourceType.AssetThumbnail:
			case ResourceType.PlaceThumbnail:
			case ResourceType.PlaceIcon:
			case ResourceType.UserThumbnail:
			case ResourceType.UserHeadshot:
			case ResourceType.GuildThumbnail:
			case ResourceType.GuildBanner:
				{
					string imagePath = string.IsNullOrWhiteSpace(item.LocalFilePath) ? item.DirectURL : item.LocalFilePath;
					Image image = await Globals.RunInBackground(() => DecodeImage(buffer, item.Resize, imagePath));
					item.Resource = ImageTexture.CreateFromImage(image);
					result = item;
					break;
				}
			default: throw new NotImplementedException();
		}

		return result;
	}

	// ---- on-disk asset cache: user://asset_cache/<type>_<id> (clients, dedicated servers and the Creator all share the same rule) ----

	/// <summary>
	/// Only catalog files are kept on disk: their bytes never change under the same id.
	/// World, guild and player pictures and item thumbnails change when their owner edits
	/// them, so a disk copy would show the old picture forever.
	/// </summary>
	public static bool KeepsOnDisk(ResourceType type) =>
		type is ResourceType.Mesh or ResourceType.Asset or ResourceType.Decal or ResourceType.Audio;

	/// <summary>
	/// Downloads use HTTPS. The one exception is a local test site (GSB_SITE_ORIGIN on
	/// loopback), which serves its own files over plain http from the same address.
	/// </summary>
	public static bool AllowedDownload(Uri serve, Uri download) =>
		download.Scheme == Uri.UriSchemeHttps ||
		(download.Scheme == Uri.UriSchemeHttp && serve.Scheme == Uri.UriSchemeHttp && serve.IsLoopback &&
			download.Authority == serve.Authority);

	private static string CachePathFor(CacheItem item)
	{
		string dir = ProjectSettings.GlobalizePath("user://asset_cache");
		return Path.Combine(dir, $"{item.Type}_{item.ID}");
	}

	private static void TryWriteCache(string path, byte[] data)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			string tmp = path + ".tmp";
			File.WriteAllBytes(tmp, data);
			File.Move(tmp, path, true);
		}
		catch (Exception e) { GD.PushWarning("Asset cache write failed: " + e.Message); }
	}

	/// <summary>
	/// The site stores assets gzip-compressed and serves them with Content-Encoding: gzip. Depending on the HTTP stack the
	/// body may arrive already decoded, still gzipped, or (behind some proxies) gzipped twice. Unwrap until the magic is gone.
	/// </summary>
	private static byte[] MaybeGunzip(byte[] data)
	{
		for (int layer = 0; layer < 3 && data.Length >= 2 && data[0] == 0x1f && data[1] == 0x8b; layer++)
		{
			using var input = new MemoryStream(data);
			using var gz = new System.IO.Compression.GZipStream(input, System.IO.Compression.CompressionMode.Decompress);
			using var output = new MemoryStream();
			gz.CopyTo(output);
			data = output.ToArray();
		}
		return data;
	}

	private static string SniffAudio(byte[] b)
	{
		if (b.Length >= 4 && b[0] == 'O' && b[1] == 'g' && b[2] == 'g' && b[3] == 'S') return "ogg";
		if (b.Length >= 4 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F') return "wav";
		return "mp3";
	}

	public string GetAssetServeURL(uint id, ResourceType itemType)
	{
		string url = itemType switch
		{
			ResourceType.Mesh => ServeURL + id + "/mesh",
			ResourceType.Asset => ServeURL + id + "/asset",
			ResourceType.Decal => ServeURL + id + "/decal",
			ResourceType.Audio => ServeURL + id + "/audio",
			ResourceType.AssetThumbnail => ServeURL + id + "/assetThumbnail",
			ResourceType.PlaceThumbnail => ServeURL + id + "/placeThumbnail",
			ResourceType.PlaceIcon => ServeURL + id + "/placeIcon",
			ResourceType.UserThumbnail => ServeURL + id + "/userAvatar",
			ResourceType.UserHeadshot => ServeURL + id + "/userAvatarHeadshot",
			ResourceType.GuildThumbnail => ServeURL + id + "/guildIcon",
			ResourceType.GuildBanner => ServeURL + id + "/guildBanner",
			_ => throw new NotImplementedException()
		};

		return url;
	}

	public void Dispose() { }

	private static async Task<CacheItem> LoadMesh(CacheItem item, byte[] buffer)
	{
		Node3D scene = await Globals.RunInBackground(() =>
		{
			using GltfDocument document = new();
			using GltfState state = new() { CreateAnimations = true };
			GoScriptBuild.Graphics.ServerSlim.ForMesh(state); // GSB: a server without a screen skips pictures

			document.AppendFromBuffer(buffer, null, state);

			return GoScriptBuild.Graphics.MeshDetail.AddLods((Node3D)document.GenerateScene(state)); // GSB: distance detail levels
		});

		// Remove arbitrary nodes that may come with the GLTF (eg. Rigidbodies)
		RemoveNonMeshNodes(scene);

		// Set mipmap texture filter for meshes
		SetMipmapTextureFilter(scene);
		FixNegScaleMeshes(scene);

		TaskCompletionSource<PackedScene> callback = new();

		Callable.From(() =>
		{
			try
			{
				PackedScene mesh = new();
				mesh.Pack(scene);
				callback.SetResult(mesh);
			}
			catch (Exception ex)
			{
				callback.SetException(ex);
			}
			finally
			{
				scene.Free();
			}
		}).CallDeferred();

		item.Resource = await callback.Task;

		return item;
	}

	private static Image DecodeImage(byte[] buffer, Vector2I? resize, string localPath = "")
	{
		Image image = new();
		string ext = localPath.GetExtension().ToLowerInvariant();
		if (ext.Length == 0 || ext.Length > 5)
		{
			// Remote assets have no filename: sniff the magic bytes.
			if (buffer.Length > 3 && buffer[0] == 0xFF && buffer[1] == 0xD8) ext = "jpg";
			else if (buffer.Length > 11 && buffer[8] == 'W' && buffer[9] == 'E' && buffer[10] == 'B' && buffer[11] == 'P') ext = "webp";
			else ext = "png";
		}
		Error error = ext switch
		{
			"jpg" or "jpeg" => image.LoadJpgFromBuffer(buffer),
			"webp" => image.LoadWebpFromBuffer(buffer),
			_ => image.LoadPngFromBuffer(buffer)
		};
		if (error != Error.Ok) throw new InvalidOperationException($"Couldn't decode local image ({error}).");

		if (resize != null)
		{
			image.Resize(resize.Value.X, resize.Value.Y, Image.Interpolation.Lanczos);
		}

		FixAlphaEdgesIfNeeded(image);
		image.GenerateMipmaps();

		return image;
	}

	private static void FixAlphaEdgesIfNeeded(Image image)
	{
		if (image.DetectAlpha() == Image.AlphaMode.None) return;
		image.FixAlphaEdges();
	}

	private static void RemoveNonMeshNodes(Node node)
	{
		foreach (Node child in node.GetChildren())
		{
			RemoveNonMeshNodes(child); // recurse first

			if (child is not (MeshInstance3D or Skeleton3D or AnimationPlayer or AnimationTree or BoneAttachment3D) &&
				child.GetType() != typeof(Node3D))
			{
				child.Free();
			}
		}
	}

	private static void SetMipmapTextureFilter(Node node)
	{
		foreach (Node child in node.GetChildren())
		{
			SetMipmapTextureFilter(child);

			if (child is MeshInstance3D meshInstance)
			{
				for (int s = 0; s < meshInstance.Mesh.GetSurfaceCount(); s++)
				{
					if (meshInstance.GetActiveMaterial(s) is BaseMaterial3D material)
					{
						if (material.AlbedoTexture is ImageTexture albedoTex)
						{
							Image img = albedoTex.GetImage();
							FixAlphaEdgesIfNeeded(img);
							img.GenerateMipmaps();
							material.AlbedoTexture = GoScriptBuild.Graphics.TextureShare.Get(img); // GSB: identical pictures load once
						}

						material.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps;
					}
				}
			}
		}
	}

	private static void FixNegScaleMeshes(Node node)
	{
		foreach (Node child in node.GetChildren())
		{
			FixNegScaleMeshes(child);

			if (child is MeshInstance3D meshInstance && meshInstance.Mesh is ArrayMesh original && meshInstance.Basis.Determinant() < 0 && original.GetBlendShapeCount() == 0)
			{
				ArrayMesh mesh = new();

				for (int s = 0; s < original.GetSurfaceCount(); s++)
				{
					Godot.Collections.Array arrays = original.SurfaceGetArrays(s);
					Material material = original.SurfaceGetMaterial(s);

					if (material is BaseMaterial3D baseMaterial && baseMaterial.CullMode == BaseMaterial3D.CullModeEnum.Disabled)
					{
						Vector3[] normals = arrays[(int)GodotMesh.ArrayType.Normal].AsVector3Array();
						for (int i = 0; i < normals.Length; i++)
						{
							normals[i] = -normals[i];
						}
						arrays[(int)GodotMesh.ArrayType.Normal] = normals;
					}

					mesh.AddSurfaceFromArrays(original.SurfaceGetPrimitiveType(s), arrays);
					mesh.SurfaceSetMaterial(s, material);
				}

				meshInstance.Mesh = mesh;
			}
		}
	}
}

internal struct ServeResponse
{
	[JsonPropertyName("url")]
	public string Url { get; set; }
}

[JsonSerializable(typeof(ServeResponse))]
[JsonSerializable(typeof(string))]
internal partial class ServeResponseGenerationContext : JsonSerializerContext { }
