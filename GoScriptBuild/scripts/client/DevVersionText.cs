// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Shared;

namespace GoScriptBuild.Client;

public partial class DevVersionText : Control
{
	public override void _Ready()
	{
		// Players never see a build or version label (release 1.0); only the Godot editor shows it.
		if (!Globals.IsInGDEditor)
		{
			Visible = false;
			return;
		}
		string buildName = "build";
		if (Globals.IsInGDEditor)
		{
			buildName = "Developer Build";
		}
		else if (Globals.IsBetaBuild)
		{
			buildName = "Beta Build";
		}
		GetNode<Label>("BuildName").Text = buildName;
		GetNode<Label>("Version").Text = Globals.AppVersion;
	}
}
