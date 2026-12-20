// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace GoScriptBuild.Datamodel.Services;

[Static("Filter"), ExplorerExclude]
[SaveIgnore]
public sealed partial class FilterService : Instance
{
	private static List<string> _profanityList = [];

	public override void Init()
	{
		base.Init();
		LoadFilter();
	}

	private static async void LoadFilter()
	{
		try
		{
			if (OS.HasFeature("offline"))
			{
				_profanityList = ["swear"];
				return;
			}
			string rawdata = await GoScriptBuildAPI.GetProfanityList();
			_profanityList = [.. rawdata.Split(["\n"], StringSplitOptions.RemoveEmptyEntries)];
		}
		catch (Exception err)
		{
			GSB.PrintErr("Failed to get profanity list: ", err);
		}
	}

	[ScriptMethod]
	public static string Filter(string input)
	{
		if (_profanityList.Count == 0) LoadFilter();
		return GoScriptBuild.Safety.ChatSafety.Filter(input, _profanityList); // built-in list until the site's arrives
	}
}
