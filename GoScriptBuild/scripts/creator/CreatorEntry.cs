// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Client.Settings.Appliers;
using GoScriptBuild.Creator.Managers;
using GoScriptBuild.Creator.Settings;
using GoScriptBuild.Creator.UI.Docks;
using GoScriptBuild.Creator.UI.Docking;
using GoScriptBuild.Creator.Utils;
using GoScriptBuild.Datamodel.Creator;
using GoScriptBuild.Shared;
using GoScriptBuild.Shared.AssetLoaders;
using GoScriptBuild.Shared.Settings;
using System;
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

		// Handle -script command line argument for headless script execution
		cmdargs.TryGetValue("script", out string? scriptPath);
		if (scriptPath != null)
		{
			// Subscribe to session ready event
			Action<CreatorSession> handler = null!;
			handler = (session) =>
			{
				CreatorService.SessionReady -= handler;
				session.RunScript(scriptPath);
				GD.Print($"Executed script: {scriptPath}");
			};
			CreatorService.SessionReady += handler;
			
			// Timeout fallback
			_ = Task.Run(async () =>
			{
				await Task.Delay(30000);
				CreatorService.SessionReady -= handler;
				GD.PrintErr("Script execution timed out waiting for session");
			});
		}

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
		if (launchToken != null)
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
		_ = ApplyWebsiteBrandAsync();

		base._Ready();
	}

	/// <summary>Animations live in the bottom dock, above the console, and slide in when selected.</summary>
	private async Task AddAnimationEditorDockAsync()
	{
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		var gui = GetNodeOrNull<Control>("GUI");
		var tabs = gui?.GetNodeOrNull<TabContainer>("Splitter/Center/BottomTabs/Tabs");
		if (tabs == null) { GD.PushWarning("Animation Editor: bottom dock tab container not found"); return; }
		AnimationBrowserDidMount = true;
		var dock = new GoScriptBuild.Creator.UI.AnimationBrowserDock
		{
			Name = "AnimationEditorDock",
			CustomMinimumSize = new Vector2(0, 240),
			SizeFlagsVertical = Control.SizeFlags.ExpandFill
		};
		tabs.AddChild(dock);
		int index = tabs.GetTabCount() - 1;
		tabs.SetTabTitle(index, "Animations");
		tabs.SetTabIcon(index, Globals.LoadUIIcon("play"));
		tabs.SetTabTooltip(index, "Browse and preview rig clips. This tab sits above the console in the bottom dock.");
		var split = gui?.GetNodeOrNull<VSplitContainer>("Splitter/Center");
		tabs.TabChanged += which => AnimateBottomDock(split, which == index);
		AnimatePanelIn(dock);
	}

	/// <summary>True once the Animations tab exists in the bottom dock.</summary>
	internal bool AnimationBrowserDidMount { get; private set; }

	/// <summary>Grows or shrinks the bottom dock so the selected tab fits.</summary>
	private static void AnimateBottomDock(VSplitContainer? split, bool expanded)
	{
		if (split == null || !GodotObject.IsInstanceValid(split)) return;
		Tween tween = split.CreateTween();
		tween.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		tween.TweenProperty(split, "split_offset", expanded ? -380 : -240, 0.22);
	}

	/// <summary>Fade and lift the new panel so the move is easy to follow.</summary>
	private static void AnimatePanelIn(Control panel)
	{
		panel.Modulate = new Color(1, 1, 1, 0);
		panel.Scale = new Vector2(1, 0.94f);
		Tween tween = panel.CreateTween();
		tween.SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		tween.TweenProperty(panel, "modulate:a", 1f, 0.22);
		tween.TweenProperty(panel, "scale", Vector2.One, 0.22);
	}

	/// <summary>Menu branding comes from the website, not from a bundled copy.</summary>
	private async Task ApplyWebsiteBrandAsync()
	{
		Texture2D? logo = await GoScriptBuild.Shared.BrandImages.LogoAsync();
		if (logo == null) return;
		Button? menuButton = GetNodeOrNull<Button>("GUI/Menu/Layout/MenuButtons/Poly");
		if (menuButton != null) menuButton.Icon = logo;
	}

	private async Task AddWebDocksAsync()
	{
		await AddAnimationEditorDockAsync();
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
			leftSingleHost.AddPanel(new DockPanel("WebAccountDock", "Account", accountDock, Globals.LoadUIIcon("user")));
		}

		// Publish no longer has a side dock: it now lives in File > Publish (PublishPopup).
	}
}
