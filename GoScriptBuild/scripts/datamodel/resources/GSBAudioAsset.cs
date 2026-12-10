// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using GoScriptBuild.Attributes;
using GoScriptBuild.Shared.AssetLoaders;

namespace GoScriptBuild.Datamodel.Resources;

[Instantiable]
public partial class GSBAudioAsset : AudioAsset
{
	private uint _audioID = 0;

	[ScriptMethod]
	public static GSBAudioAsset FromID([ScriptingCaller] Script caller, uint id)
	{
		GSBAudioAsset asset = (GSBAudioAsset)NetworkedObject.NewFromScript(caller, "GSBAudioAsset")!;
		asset.AudioID = id;
		return asset;
	}

	[ScriptProperty]
	public uint AudioID
	{
		get => _audioID;
		set
		{
			_audioID = value;
			LoadResource();
			OnPropertyChanged();
		}
	}

	public override void LoadResource()
	{
		if (!string.IsNullOrWhiteSpace(LocalFilePath))
		{
			AssetLoader.Singleton.GetResource(
				new() { Type = ResourceType.Audio, LocalFilePath = LocalFilePath },
				InvokeResourceLoaded
			);
			return;
		}
		if (AudioID == 0) return;
		AssetLoader.Singleton.GetResource(
			new() { Type = ResourceType.Audio, ID = AudioID },
			InvokeResourceLoaded
		);
	}
}
