// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Client.Settings.Appliers;
using GoScriptBuild.Creator.Managers;
using GoScriptBuild.Creator.Settings;
using GoScriptBuild.Creator.Utils;
using GoScriptBuild.Datamodel.Creator;
using GoScriptBuild.Shared;
using GoScriptBuild.Shared.AssetLoaders;
using GoScriptBuild.Shared.Settings;
using System.Collections.Generic;
using System.IO;

namespace GoScriptBuild.Creator;

public partial class CreatorEntry : Node
{
	public const int CreatorPort = 24220;

	private string? _pendingProjectPath;

	public async override void _EnterTree()
	{
		Dictionary<string, string> cmdargs = Globals.ReadCmdArgs();
		cmdargs.TryGetValue("token", out string? launchToken);

		CreatorService creatorService = new();
		AddChild(creatorService);

		CreatorSettingsService creatorSettingsService = new()
		{
			Name = "CreatorSettingsService"
		};
		AddChild(creatorSettingsService, true, InternalMode.Front);
		creatorSettingsService.Init();

		AssetLoader.Singleton.MaxConcurrentRequests = creatorSettingsService.Get<int>(SharedSettingKeys.Advanced.AssetQueue);

		creatorSettingsService.AddChild(new GraphicsSettingsApplier { Name = GraphicsSettingsApplier.NodeName, Settings = creatorSettingsService }, true, InternalMode.Front);

		GetViewport().GuiEmbedSubwindows = true;

		// Defer project opening to _Ready so the full UI tree (incl. Tabs) is ready first
		cmdargs.TryGetValue("proj", out _pendingProjectPath);

		// Import legacy world cmd arguments
		cmdargs.TryGetValue("liin", out string? legacyImportIn);
		cmdargs.TryGetValue("liout", out string? legacyImportOut);

		if (legacyImportIn != null && legacyImportOut != null)
		{
			_ = ProjectManager.ImportLegacyWorld(legacyImportIn, legacyImportOut, new() { MainWorld = "main.gsb", ProjectName = new DirectoryInfo(legacyImportOut).Name });
		}

		// Login creator with token
		if (launchToken != null && !GoScriptBuildCreatorAPI.IsLocalMode)
		{
			await GoScriptBuildCreatorAPI.LoginWithToken(launchToken);
		}
	}

	public override void _Ready()
	{
		if (_pendingProjectPath != null)
		{
			_ = CreatorService.Singleton.CreateNewSession(_pendingProjectPath);
			_pendingProjectPath = null;
		}
		base._Ready();
	}
}
