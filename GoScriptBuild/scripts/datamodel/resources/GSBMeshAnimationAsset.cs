// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using GoScriptBuild.Shared.AssetLoaders;

namespace GoScriptBuild.Datamodel.Resources;

[Instantiable]
public partial class GSBMeshAnimationAsset : MeshAnimationAsset
{
	private uint _assetID;

	[ScriptMethod]
	public static GSBMeshAnimationAsset FromID([ScriptingCaller] Script caller, uint id)
	{
		GSBMeshAnimationAsset asset = (GSBMeshAnimationAsset)NetworkedObject.NewFromScript(caller, "GSBMeshAnimationAsset")!;
		asset.AssetID = id;
		return asset;
	}

	[ScriptProperty]
	public uint AssetID
	{
		get => _assetID;
		set
		{
			_assetID = value;
			LoadResource();
			OnPropertyChanged();
		}
	}

	public override void LoadResource()
	{
		if (!string.IsNullOrWhiteSpace(LocalFilePath))
		{
			AssetLoader.Singleton.GetResource(
				new() { Type = ResourceType.Mesh, LocalFilePath = LocalFilePath },
				OnMeshResourceLoaded
			);
			return;
		}
		AssetLoader.Singleton.GetResource(
			new() { Type = ResourceType.Mesh, ID = AssetID },
			OnMeshResourceLoaded
		);
	}

	private void OnMeshResourceLoaded(Resource res)
	{
		if (res is PackedScene scene)
		{
			Node obj = scene.Instantiate<Node>();
			AnimationPlayer? animPlay = obj.GetNodeOrNull<AnimationPlayer>("AnimationPlayer");

			if (animPlay != null)
			{
				var libList = animPlay.GetAnimationLibraryList();
				if (libList.Count != 0)
				{
					AnimationLibrary lib = animPlay.GetAnimationLibrary(libList[0]);
					AnimationLibrary flib = (AnimationLibrary)lib.DuplicateDeep();
					InvokeResourceLoaded(flib);
				}
			}

			obj.Free();
			obj.Dispose();
		}
	}
}
