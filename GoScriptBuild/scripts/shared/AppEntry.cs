// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Client;
#if DEBUG
using System;
using GoScriptBuild.DatamodelTest;
#endif
using GoScriptBuild.DocsGen;
using System.Collections.Generic;
using static GoScriptBuild.Shared.Globals;

namespace GoScriptBuild.Shared;

public partial class AppEntry : Node
{
	public async override void _Ready()
	{
		Dictionary<string, string> cmdargs = ReadCmdArgs();
		bool isApiRefGen = cmdargs.ContainsKey("genapi");
		bool isCreator = cmdargs.ContainsKey("creator");
		bool isLtChild = cmdargs.ContainsKey("ltchild");
		bool isSolo = cmdargs.ContainsKey("solo");

		if (cmdargs.TryGetValue("wait", out string? waitTime))
		{
			await Singleton.WaitAsync(float.Parse(waitTime));
		}

		if (isApiRefGen && IsInGDEditor)
		{
			GSB.Print("Generating references...");
			APIReferenceGenerator.GenerateRefFile();
			GSB.Print("Completed! Exiting...");
			Globals.Singleton.Quit();
			return;
		}

#if DEBUG
		// Datamodel test block
		bool isDMTest = cmdargs.ContainsKey("dmtest");
		if (isDMTest)
		{
			DatamodelTestEntry dt = new();
			AddChild(dt);
			try
			{
				dt.Entry();
			}
			catch (Exception ex)
			{
				GSB.PrintErr(ex);
				Singleton.Quit(force: true, code: 1);
			}
			return;
		}
#endif

		AppEntryEnum entry = AppEntryEnum.Client;
		if (OS.HasFeature("client"))
		{
			entry = AppEntryEnum.Client;
		}
		if (OS.HasFeature("creator") || isCreator)
		{
			entry = AppEntryEnum.Creator;
		}
		if (OS.HasFeature("mobile-ui"))
		{
			entry = AppEntryEnum.MobileUI;
		}
		if (OS.HasFeature("renderer"))
		{
			entry = AppEntryEnum.Renderer;
		}
		// LAUNCHER-ADD: separate join/host launcher entries. Children (lan-join /
		// lan-dedicated) fall through to the normal Client entry.
		if (OS.HasFeature("launcher") && !cmdargs.ContainsKey("lan-join"))
		{
			entry = AppEntryEnum.Launcher;
		}
		if (OS.HasFeature("hostlauncher") && !cmdargs.ContainsKey("lan-dedicated"))
		{
			entry = AppEntryEnum.HostLauncher;
		}

		if (isSolo)
		{
			entry = AppEntryEnum.Client;
		}

		if (isLtChild)
		{
			entry = AppEntryEnum.Client;
		}

		// LAUNCHER-ADD: children spawned by the launchers (lan-join / lan-dedicated)
		// must always run the normal Client entry, even in a creator-based host build.
		if (cmdargs.ContainsKey("lan-join") || cmdargs.ContainsKey("lan-dedicated"))
		{
			entry = AppEntryEnum.Client;
		}

		Callable.From(() =>
		{
			Node app = Globals.Singleton.SwitchEntry(entry);
			if (app is ClientEntry ce)
			{
				ce.Entry();
			}
			QueueFree();
		}).CallDeferred();
	}
}
