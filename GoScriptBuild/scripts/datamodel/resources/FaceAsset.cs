// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;

namespace GoScriptBuild.Datamodel.Resources;

/// <summary>
/// Workspace helper node for a face asset (decal/image) downloaded from the website.
/// Assign its Image to a GoScriptBuildModel.FaceImage to apply the face.
/// </summary>
[Instantiable, ExplorerExclude, SaveIgnore]
public partial class FaceAsset : Instance
{
    [Editable, CloneIgnore] public GSBImageAsset? Image { get; set; }

}