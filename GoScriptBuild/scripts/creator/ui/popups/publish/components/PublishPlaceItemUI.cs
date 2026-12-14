// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared.AssetLoaders;

namespace GoScriptBuild.Creator.UI.Components;

public partial class PublishPlaceItemUI : Button
{
	[Export] private TextureRect _iconRect = null!;
	[Export] private Label _placeNameLabel = null!;

	public CreatorPlaceItem Target;

	public override void _Ready()
	{
		_placeNameLabel.Text = Target.Name;

		if (string.IsNullOrEmpty(Target.IconUrl)) return;
		WebAssetLoader.Singleton.GetResource(new() { URL = Target.IconUrl }, r =>
		{
			if (!IsInstanceValid(this)) return;
			_iconRect.Texture = (Texture2D)r;
		});
	}
}
