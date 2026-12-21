// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// LAUNCHER-ADD: entry for the host launcher.

using Godot;
using GoScriptBuild.Client.UI;

namespace GoScriptBuild.HostLauncher;

public partial class HostLauncherEntry : Node
{
	public override void _Ready()
	{
		GoScriptBuild.Hosting.HostServerDialog.OpenStandalone(this); // GSB: the shared Host a Server form
	}
}