// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using System.Threading.Tasks;

namespace GoScriptBuild.Shared;

public static class BrandImages
{
	// Use the same raster as the packaged application, including on first offline launch.
	public static Texture2D? CachedLogo => GD.Load<Texture2D>("res://icon.png");
	public static Task<Texture2D?> LogoAsync() => Task.FromResult(CachedLogo);
}
