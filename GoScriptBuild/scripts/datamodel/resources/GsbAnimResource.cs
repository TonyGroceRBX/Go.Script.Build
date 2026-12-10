// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;

namespace GoScriptBuild.Datamodel.Resources;

/// <summary>
/// Workspace helper node for a .gsbanim custom animation downloaded from the website.
/// Use Animator.ImportCustomAnimation(AnimData) to register it, then play via Animator.PlayCustomAnimation(name).
/// </summary>
[Instantiable, ExplorerExclude, SaveIgnore]
public partial class GsbAnimResource : Instance
{
    [Editable, CloneIgnore] public GsbAnimFile? AnimData { get; set; }

}