// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// LAUNCHER-ADD: entry for the join-server launcher.

using Godot;
using GoScriptBuild.Client.UI;

namespace GoScriptBuild.Launcher;

public partial class LauncherEntry : Node
{
	public override void _Ready()
	{
		ServerLauncherWindow window = new();
		window.CloseRequested += () => Shared.Globals.Singleton.Quit();
		AddChild(window);
		window.Open();
	}
}
