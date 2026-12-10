// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using GoScriptBuild.Attributes;
using GoScriptBuild.Datamodel.Resources;
using System.Collections.Generic;

namespace GoScriptBuild.Datamodel.Services;

[Static("Assets")]
[ExplorerExclude]
[SaveIgnore]
public sealed partial class AssetsService : Instance
{
	public readonly Dictionary<string, FileLinkAsset> FileLinks = [];

	public override void PreDelete()
	{
		FileLinks.Clear();
		base.PreDelete();
	}

	[ScriptMethod, Obsolete("Use .New static instead")]
	public BaseAsset? NewAsset(string assetClassName)
	{
		NetworkedObject? obj = NewInternal(assetClassName, Root);
		if (obj is not BaseAsset)
		{
			obj?.Destroy();
			return null;
		}
		return (BaseAsset)obj;
	}

	[ScriptMethod, Obsolete("Use .New static instead")]
	public GSBImageAsset? NewPTImage(uint imgID)
	{
		GSBImageAsset ptImg = New<GSBImageAsset>();
		ptImg.ImageID = imgID;
		return ptImg;
	}

	[ScriptMethod, Obsolete("Use .New static instead")]
	public GSBAudioAsset? NewPTAudio(uint audioID)
	{
		GSBAudioAsset ptAudio = New<GSBAudioAsset>();
		ptAudio.AudioID = audioID;
		return ptAudio;
	}

	[ScriptMethod, Obsolete("Use .New static instead")]
	public GSBMeshAsset? NewPTMesh(uint assetID)
	{
		GSBMeshAsset ptMesh = New<GSBMeshAsset>();
		ptMesh.AssetID = assetID;
		return ptMesh;
	}

	[ScriptMethod(Permissions = Scripting.ScriptPermissionFlags.IORead)]
	public FileLinkAsset GetFileLinkByPath(string path)
	{
		if (FileLinks.TryGetValue(Root.IO.GetIDFromPath(path), out FileLinkAsset? link)) return link;
		FileLinkAsset fl = new()
		{
			Root = Root,
			LinkedID = Root.IO.GetIDFromPath(path),
		};
		return fl;
	}


	[ScriptMethod(Permissions = Scripting.ScriptPermissionFlags.IORead)]
	public FileLinkAsset GetFileLinkByID(string id)
	{
		if (FileLinks.TryGetValue(id, out FileLinkAsset? link)) return link;
		FileLinkAsset fl = new()
		{
			Root = Root,
			LinkedID = id,
		};
		return fl;
	}

	internal void RegisterFileLink(FileLinkAsset fl)
	{
		FileLinks.TryAdd(fl.LinkedID, fl);
	}

	internal void DeregisterFileLink(FileLinkAsset fl)
	{
		FileLinks.Remove(fl.LinkedID);
	}
}
