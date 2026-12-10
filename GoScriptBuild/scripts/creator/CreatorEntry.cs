// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Client.Settings.Appliers;
using GoScriptBuild.Creator.Managers;
using GoScriptBuild.Creator.Settings;
#if GSB_WEB_DOCKS
using GoScriptBuild.Creator.UI.Docks;
#endif
using GoScriptBuild.Creator.UI.Docking;
using GoScriptBuild.Creator.Utils;
using GoScriptBuild.Datamodel.Creator;
using GoScriptBuild.Shared;
using GoScriptBuild.Shared.AssetLoaders;
using GoScriptBuild.Shared.Settings;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GoScriptBuild.Creator;

public partial class CreatorEntry : Node
{
	public const int CreatorPort = 24220;

	private string? _pendingProjectPath;

	public async override void _EnterTree()
	{
		Dictionary<string, string> cmdargs = Globals.ReadCmdArgs();
		cmdargs.TryGetValue("token", out string? launchToken);

		// Handle goscriptbuild:// deeplink (join/edit)
		cmdargs.TryGetValue("deeplink", out string? deeplinkUri);
		uint? deeplinkPlaceId = null;
		if (!string.IsNullOrWhiteSpace(deeplinkUri))
		{
			var parsed = Globals.ParseDeeplink(deeplinkUri);
			if (parsed != null)
			{
				deeplinkPlaceId = parsed.Value.PlaceId;
				launchToken ??= parsed.Value.Token;
				if (parsed.Value.Action == "edit")
				{
					// Worlds are not hosted by the website (creators keep their own project files), so there is
					// nothing to download. Start normally; open your project from the Creator's start screen.
					GD.Print($"Deeplink 'edit' for place #{deeplinkPlaceId}: open your local project from the Creator.");
				}
				else if (parsed.Value.Action == "join")
				{
					GD.Print($"Deeplink 'join' received in Creator build; use Client build to play");
				}
			}
		}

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

		// Add web integration docks to Creator UI
		_ = AddWebDocksAsync();

		base._Ready();
	}

	/// <summary>Registers the .gsbanim Animation Editor as a Creator panel (right dock, next to Properties).</summary>
	private async Task AddAnimationEditorDockAsync()
	{
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		var gui = GetNodeOrNull<Control>("GUI");
		var host = gui?.GetNodeOrNull<GoScriptBuild.Creator.UI.Docking.DockHost>("Splitter/Right/DockRegion/Single");
		if (host == null) { GD.PushWarning("Animation Editor: right dock host not found"); return; }
		var dock = new GoScriptBuild.Creator.UI.AnimationEditorDock { Name = "AnimationEditorDock" };
		host.AddPanel(new GoScriptBuild.Creator.UI.Docking.DockPanel("AnimationEditorDock", "Animations", dock, Globals.LoadUIIcon("play")));
	}

	private async Task AddWebDocksAsync()
	{
		await AddAnimationEditorDockAsync();
#if !GSB_WEB_DOCKS
		return;
#else
		// Wait for GUI to be ready
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

		// Find the GUI node (CreatorInterface) and its dock regions
		var gui = GetNodeOrNull<Control>("GUI");
		if (gui == null) return;

		// Get the DockHost nodes to add panels properly
		var leftSingleHost = gui.GetNodeOrNull<DockHost>("Splitter/Left/DockRegion/Single");
		if (leftSingleHost != null)
		{
			var accountDock = new WebAccountDock { Name = "WebAccountDock" };
			var toolboxDock = new WebToolboxDock { Name = "WebToolboxDock" };
			leftSingleHost.AddPanel(new DockPanel("WebAccountDock", "Account", accountDock, Globals.LoadIcon("User")));
			leftSingleHost.AddPanel(new DockPanel("WebToolboxDock", "Toolbox", toolboxDock, Globals.LoadIcon("Package")));
		}

		var rightSingleHost = gui.GetNodeOrNull<DockHost>("Splitter/Right/DockRegion/Single");
		if (rightSingleHost != null)
		{
			var publishDock = new WebPublishDock { Name = "WebPublishDock" };
			rightSingleHost.AddPanel(new DockPanel("WebPublishDock", "Publish", publishDock, Globals.LoadIcon("Upload")));
		}
#endif
	}
}
