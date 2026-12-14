// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using GoScriptBuild.Attributes;
using GoScriptBuild.Shared.AssetLoaders;
using System;

namespace GoScriptBuild.Datamodel.Resources;

[Instantiable]
public partial class GSBImageAsset : ImageAsset
{
	private uint _imageID;
	private ImageTypeEnum _imageType;

	[ScriptMethod]
	public static GSBImageAsset FromID([ScriptingCaller] Script caller, uint id)
	{
		GSBImageAsset asset = (GSBImageAsset)NetworkedObject.NewFromScript(caller, "GSBImageAsset")!;
		asset.ImageID = id;
		return asset;
	}

	[ScriptProperty, SyncVar]
	public uint ImageID
	{
		get => _imageID;
		set
		{
			_imageID = value;
			QueueLoadResource();
			OnPropertyChanged();
		}
	}

	[ScriptProperty, SyncVar]
	public ImageTypeEnum ImageType
	{
		get => _imageType;
		set
		{
			_imageType = value;
			QueueLoadResource();
			OnPropertyChanged();
		}
	}

	internal string? DirectImageURL { get; private set; }

	public override void LoadResource()
	{
		if (!string.IsNullOrWhiteSpace(LocalFilePath))
		{
			AssetLoader.Singleton.GetRawCache(
				new() { Type = ResourceType.Decal, LocalFilePath = LocalFilePath },
				OnResourceLoaded
			);
			return;
		}
		if (ImageID == 0) { return; }
		ResourceType resourceType = ImageType switch
		{
			ImageTypeEnum.Asset => ResourceType.Decal,
			ImageTypeEnum.AssetThumbnail => ResourceType.AssetThumbnail,
			ImageTypeEnum.WorldThumbnail => ResourceType.PlaceThumbnail,
			ImageTypeEnum.UserAvatar => ResourceType.UserThumbnail,
			ImageTypeEnum.UserAvatarHeadshot => ResourceType.UserHeadshot,
			ImageTypeEnum.GuildIcon => ResourceType.GuildThumbnail,
			ImageTypeEnum.GuildBanner => ResourceType.GuildBanner,
			ImageTypeEnum.PlaceIcon => ResourceType.PlaceIcon,
			_ => throw new NotImplementedException()
		};

		AssetLoader.Singleton.GetRawCache(
			new() { Type = resourceType, ID = ImageID },
			OnResourceLoaded
		);
	}

	private void OnResourceLoaded(CacheItem cacheItem)
	{
		if (string.IsNullOrEmpty(LocalFilePath)
			? cacheItem.ID != ImageID || !string.IsNullOrEmpty(cacheItem.LocalFilePath)
			: cacheItem.LocalFilePath != LocalFilePath) return;
		DirectImageURL = cacheItem.DirectURL;
		InvokeResourceLoaded(cacheItem.Resource);
	}
}

[ScriptEnum]
public enum ImageTypeEnum
{
	Asset,
	AssetThumbnail,
	WorldThumbnail,
	UserAvatar,
	UserAvatarHeadshot,
	GuildIcon,
	GuildBanner,
	PlaceIcon
}
