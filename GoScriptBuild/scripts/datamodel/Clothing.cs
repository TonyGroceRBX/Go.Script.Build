// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using GoScriptBuild.Datamodel.Resources;

namespace GoScriptBuild.Datamodel;

[Instantiable]
public partial class Clothing : Instance
{
	public enum ClothingType
	{
		Shirt,
		Pants
	}

	private ImageAsset? _asset;
	private GoScriptBuildModel? _target;

	internal Texture2D? ClothTexture;

	[Editable, ScriptProperty, SyncVar]
	public ClothingType Type
	{
		get;
		set
		{
			if (field == value) return;
			field = value;
			NotifyCharacter();
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty, SyncVar]
	public ImageAsset? Image
	{
		get => _asset;
		set
		{
			if (_asset == value) return;
			if (_asset != null)
			{
				_asset.ResourceLoaded -= OnResourceLoaded;
				_asset.UnlinkFrom(this);
			}
			_asset = value;
			ClothTexture = null;
			NotifyCharacter();
			if (_asset != null)
			{
				_asset.LinkTo(this);
				_asset.ResourceLoaded += OnResourceLoaded;
				if (_asset.IsResourceLoaded && _asset.Resource != null)
				{
					OnResourceLoaded(_asset.Resource);
				}
				else
				{
					_asset.QueueLoadResource();
				}
			}
			OnPropertyChanged();
		}
	}

	private void OnResourceLoaded(Resource resource)
	{
		if (resource is Texture2D txt2d)
		{
			ClothTexture = txt2d;
			NotifyCharacter();
		}
	}

	private void NotifyCharacter()
	{
		_target?.QueueRenderCloth();
	}

	public override void EnterTree()
	{
		base.EnterTree();
		if (Parent is GoScriptBuildModel c)
		{
			_target = c;
			NotifyCharacter();
		}
	}

	public override void PostIndexMove()
	{
		NotifyCharacter();
		base.PostIndexMove();
	}

	public override void ExitTree()
	{
		base.ExitTree();
		NotifyCharacter();
		_target = null;
	}
}
