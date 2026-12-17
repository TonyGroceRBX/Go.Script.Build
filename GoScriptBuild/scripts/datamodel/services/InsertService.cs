// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using GoScriptBuild.Datamodel.Resources;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Scripting;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Threading.Tasks;
#if CREATOR
using GoScriptBuild.Datamodel.Creator;
#endif

namespace GoScriptBuild.Datamodel.Services;

[Static("Insert"), ExplorerExclude, SaveIgnore]
public sealed partial class InsertService : Instance
{
	private readonly GSBHttpClient _httpClient = new();
	private static readonly ConcurrentDictionary<int, APIStoreItem> _storeItemCache = [];

	[ScriptMethod, Attributes.Obsolete("Use ModelAsync instead")]
	public void Model(int id, GSBCallback? callback = null)
	{
		_ = ModelAsync(id).ContinueWith(tsk =>
		{
			if (tsk.IsCompletedSuccessfully)
			{
				callback?.Invoke(tsk.Result);
			}
		});
	}

	[ScriptMethod]
	public NPC DefaultNPC()
	{
		var npc = New<NPC>();
		InitializeDefaultNPC(npc);
		return npc;
	}

	[ScriptMethod]
	public void InitializeDefaultNPC(NPC npc)
	{
		int owner = npc.NetworkAuthority;

		// Clone the creator's configured character template when available.
		CharacterModel ptm = Root.PlayerDefaults.CharacterTemplate != null
			? (CharacterModel)Root.PlayerDefaults.CharacterTemplate.Clone()
			: DefaultCharacter();
		npc.Character = ptm;
		ptm.Name = "Character";
		ptm.Parent = npc;
		ptm.LocalPosition = Vector3.Zero;
		ptm.LocalRotation = Vector3.Zero;
		ptm.LocalSize = Vector3.One;
		ptm.SetNetworkAuthority(npc.NetworkAuthority, false);
		if (ptm is GoScriptBuildModel goScriptBuildModel)
		{
			goScriptBuildModel.Animator?.SetNetworkAuthority(owner, false);
		}

		// Jump sound
		BuiltInAudioAsset audio = New<BuiltInAudioAsset>();
		audio.AudioPreset = BuiltInAudioAsset.BuiltInAudioPresetEnum.Jump;
		var jumpSound = New<Sound>();
		jumpSound.Name = "JumpSound";
		jumpSound.Parent = npc;
		jumpSound.Volume = 0.5f;
		jumpSound.Audio = audio;
		jumpSound.Autoplay = false;
		jumpSound.Loop = false;
		jumpSound.PlayInWorld = true;
		jumpSound.SetNetworkAuthority(owner, false);

		npc.JumpSound = jumpSound;

		jumpSound.LocalPosition = Vector3.Zero;
		jumpSound.LocalRotation = Vector3.Zero;
		jumpSound.LocalSize = Vector3.One;
	}

	[ScriptMethod]
	public GoScriptBuildModel DefaultCharacter()
	{
		var ptm = New<GoScriptBuildModel>();
		var animator = New<Animator>();
		animator.AutoInit = false;
		animator.Name = "Animator";
		animator.Parent = ptm;
		ptm.Animator = animator;

		return ptm;
	}

	[ScriptMethod]
	public async Task<Instance?> ModelAsync(int id)
	{
		using HttpResponseMessage msg = await _httpClient.GetAsync(Globals.ApiUrl("/v1/models/get-model?id=" + id));
		byte[] modelBytes = await msg.Content.ReadAsByteArrayAsync();
		Instance? model = await DatamodelLoader.LoadModelBytes(Root, modelBytes, Root.TemporaryContainer);
		return model;
	}

#if CREATOR
	public async Task<Instance?> CreatorImportWebModel(int id, string? optionalName = null)
	{
		string token = GoScriptBuild.Creator.Utils.GoScriptBuildCreatorAPI.Token;
		if (token.Length == 0) _httpClient.DefaultRequestHeaders.Remove("Authorization");
		else _httpClient.DefaultRequestHeaders["Authorization"] = "Bearer " + token;
		using HttpResponseMessage msg = await _httpClient.GetAsync(Globals.ApiUrl("/v1/models/get-model?id=" + id));
		msg.EnsureSuccessStatusCode();
		byte[] modelBytes = await msg.Content.ReadAsByteArrayAsync();

		if (optionalName != null)
		{
			string importFolderName = await DatamodelLoader.GetImportFolderName(modelBytes);

			if (Root.LinkedSession.FileExists(Globals.ToolboxFolderName + "/" + importFolderName + "/"))
			{
				if (!await CreatorService.Interface.PromptConfirmation(importFolderName + " already exists, do you want to update it?")) return null;
			}
		}

		Instance? model = await DatamodelLoader.LoadModelBytes(Root, modelBytes, Root.TemporaryContainer, optionalName);
		return model;
	}
#endif

	[ScriptMethod]
	public async Task<Clothing?> ClothingAsync(int id)
	{
		APIStoreItem storeItem = await GetStoreItemCachedAsync(id);

		GSBImageAsset imageAsset = New<GSBImageAsset>();
		imageAsset.ImageID = (uint)id;
		imageAsset.ImageType = ImageTypeEnum.Asset;

		Clothing clothing = New<Clothing>();
		clothing.Name = storeItem.Name;
		clothing.Image = imageAsset;

		return clothing;
	}

	[ScriptMethod]
	public async Task<Accessory?> AccessoryAsync(int id)
	{
		APIStoreItem storeItem = await GetStoreItemCachedAsync(id);
		return CreateAccessory(id, storeItem.Name, storeItem.AccessoryType);
	}

	internal Accessory CreateAccessory(int id, string name, string? accessoryType)
	{
		GSBMeshAsset meshAsset = New<GSBMeshAsset>();
		meshAsset.AssetID = (uint)id;

		Accessory accessory = New<Accessory>(this);
		Mesh mesh = New<Mesh>();
		mesh.Size = Vector3.One;
		mesh.Parent = accessory;
		mesh.Asset = meshAsset;

		accessory.LocalRotation = Vector3.Zero;
		mesh.LocalRotation = Vector3.Zero;
		// Hats and meshes are authored in avatar model units, so no extra shrink.
		// The old 0.5 made every hat a tiny speck on the head.
		accessory.Size = Vector3.One;

		mesh.IncludeOffset = true;
		mesh.Name = "Mesh";
		mesh.CanCollide = false;
		mesh.Anchored = true;
		accessory.Name = name;

		// The attachment node already sits at the crown, the neck or the hips, so the
		// mesh stays at the attachment origin. The old offsets put hats below the feet.
		mesh.LocalPosition = Vector3.Zero;

		if (accessoryType == "backAccessory" || accessoryType == "frontAccessory" || accessoryType == "waistAccessory")
		{
			accessory.TargetAttachment = GoScriptBuildModel.CharacterAttachmentEnum.LowerTorso;
		}
		else if (accessoryType == "neckAccessory" || accessoryType == "shoulderAccessory")
		{
			accessory.TargetAttachment = GoScriptBuildModel.CharacterAttachmentEnum.UpperTorso;
		}
		else
		{
			accessory.TargetAttachment = GoScriptBuildModel.CharacterAttachmentEnum.Head;
			mesh.TextureFilter = GoScriptBuild.Enums.TextureFilterEnum.Linear;
		}

		return accessory;
	}

	[ScriptMethod]
	public async Task<Tool?> ToolAsync(int id)
	{
		APIStoreItem storeItem = await GetStoreItemCachedAsync(id);
		return CreateTool(id, storeItem.Name);
	}

	internal Tool CreateTool(int id, string name)
	{
		GSBMeshAsset meshAsset = New<GSBMeshAsset>();
		meshAsset.AssetID = (uint)id;

		GSBImageAsset icon = New<GSBImageAsset>();
		icon.ImageID = (uint)id;
		icon.ImageType = ImageTypeEnum.AssetThumbnail;

		Tool tool = New<Tool>(this);
		Mesh mesh = New<Mesh>()!;
		mesh.Size = Vector3.One;
		mesh.Parent = tool;
		mesh.Asset = meshAsset;

		tool.Droppable = false;
		tool.IconImage = icon;

		tool.LocalRotation = Vector3.Zero;
		mesh.LocalRotation = Vector3.Zero;
		tool.Size = new Vector3(0.5f, 0.5f, 0.5f);

		mesh.IncludeOffset = true;
		mesh.Name = "Mesh";
		mesh.CanCollide = false;
		mesh.Anchored = true;
		tool.Name = name;

		mesh.LocalPosition = new Vector3(1f, -7f, -3f);

		return tool;
	}

	/// <summary>
	/// Loads an asset from a local .gsb file (downloaded from website) and spawns it in the workspace.
	/// Used by WebToolboxDock for catalog/my-creations items.
	/// </summary>
#if CREATOR && GSB_WEB_DOCKS
	public async Task<Instance?> InsertAssetFromFileAsync(uint assetId, string assetType, string filePath)
	{
		byte[] gzipped = await File.ReadAllBytesAsync(filePath);
		if (gzipped == null || gzipped.Length == 0) return null;

		// Decompress Zstd if needed (first byte check: 0x7B = JSON, else Zstd)
		byte[] decompressed = Globals.IsZstdCompressed(gzipped) ? GoScriptBuild.Utils.CompressionUtils.ZstdDecompress(gzipped) : gzipped;

		return assetType switch
		{
			"model" or "mesh" => await DatamodelLoader.LoadModelBytes(Root, decompressed, Root.TemporaryContainer, $"Asset_{assetId}"),
			"shirt" or "pants" => await InsertClothingFromBytesAsync(decompressed, assetId, assetType),
			"hat" or "backAccessory" or "frontAccessory" or "neckAccessory" or "shoulderAccessory" or "waistAccessory" =>
				await InsertAccessoryFromBytesAsync(decompressed, assetId, assetType),
			"face" => await InsertFaceFromBytesAsync(decompressed, assetId),
			"audio" => await InsertAudioFromBytesAsync(decompressed, assetId),
			"gsbanim" => await InsertGsbAnimFromBytesAsync(decompressed, assetId),
			_ => null
		};
	}

	private async Task<Clothing?> InsertClothingFromBytesAsync(byte[] modelBytes, uint assetId, string assetType)
	{
		// Clothing assets are stored as Image assets (texture), but website may store as model bytes
		// For now, treat as image asset via GSBImageAsset
		var imageAsset = New<GSBImageAsset>();
		imageAsset.ImageID = assetId;
		imageAsset.ImageType = ImageTypeEnum.Asset;

		var clothing = New<Clothing>();
		clothing.Name = $"Asset_{assetId}";
		clothing.Image = imageAsset;

		// Determine ClothingType by assetType
		if (assetType == "pants")
			clothing.ClothingType = ClothingType.Pants;
		else
			clothing.ClothingType = ClothingType.Shirt;

		// Add to workspace
		clothing.Parent = Root.Workspace;
		return clothing;
	}

	private async Task<Accessory?> InsertAccessoryFromBytesAsync(byte[] modelBytes, uint assetId, string accessoryType)
	{
		var meshAsset = New<GSBMeshAsset>();
		meshAsset.AssetID = assetId;

		return CreateAccessory((int)assetId, $"Asset_{assetId}", accessoryType);
	}

	private async Task<Instance?> InsertFaceFromBytesAsync(byte[] modelBytes, uint assetId)
	{
		// Faces are applied via GSBImageAsset to a character's FaceImage property.
		// Create the image asset and add to workspace for easy assignment.
		var imageAsset = New<GSBImageAsset>();
		imageAsset.ImageID = assetId;
		imageAsset.ImageType = ImageTypeEnum.Asset;

		// Wrap in a helper node for the Creator workspace
		var faceAsset = New<FaceAsset>();
		faceAsset.Name = $"Face_{assetId}";
		faceAsset.Image = imageAsset;
		faceAsset.Parent = Root.Workspace;
		return faceAsset;
	}

	private async Task<Sound?> InsertAudioFromBytesAsync(byte[] modelBytes, uint assetId)
	{
		var audioAsset = New<GSBAudioAsset>();
		audioAsset.AudioID = assetId;

		var sound = New<Sound>();
		sound.Name = $"Audio_{assetId}";
		sound.Audio = audioAsset;
		sound.Parent = Root.Workspace;
		return sound;
	}

	private async Task<Instance?> InsertGsbAnimFromBytesAsync(byte[] modelBytes, uint assetId)
	{
		// .gsbanim files are plain JSON, not Zstd compressed
		string json = System.Text.Encoding.UTF8.GetString(modelBytes);
		var animData = System.Text.Json.JsonSerializer.Deserialize(json, GoScriptBuild.Datamodel.GsbAnimFileJsonContext.Default.GsbAnimFile);
		if (animData == null) return null;

		// Import via Animator.ImportCustomAnimation
		var animator = Root.PlayerDefaults.CharacterTemplate?.GetNodeOrNull<Animator>("Animator");
		if (animator != null)
		{
			animator.ImportCustomAnimation(animData);
		}
		// Add as a resource node for easy access
		var animRes = New<GsbAnimResource>();
		animRes.Name = $"GsbAnim_{assetId}";
		animRes.AnimData = animData;
		animRes.Parent = Root.Workspace;
		return animRes;
	}
#endif

	private static async Task<APIStoreItem> GetStoreItemCachedAsync(int id)
	{
		if (_storeItemCache.TryGetValue(id, out var cached))
			return cached;

		APIStoreItem storeItem = await GoScriptBuildAPI.GetStoreItem(id);
		_storeItemCache[id] = storeItem;
		return storeItem;
	}
}
