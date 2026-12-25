// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Shared;
using GoScriptBuild.Shared.Settings;
using System;
using System.Collections.Generic;

namespace GoScriptBuild.Client.Settings;

public sealed partial class ClientSettingsService : SettingsServiceBase
{
	private const string SettingsPathConst = "user://settings_client.json";
	private const string RenderingMethodMigrationPath = "user://rendering_method_migration";
	public static ClientSettingsService Instance { get; private set; } = null!;

	public ClientEntry Entry { get; init; } = null!;

	protected override string SettingsPath => SettingsPathConst;
	protected override IReadOnlyDictionary<string, SettingDef> Registry => ClientSettingsRegistry.Definitions;

	public ClientSettingsService()
	{
		Instance = this;
	}

	public void Init()
	{
		bool settingsExists = FileAccess.FileExists(SettingsPathConst);
		Load();
		MigrateRenderingMethod();
		ApplyDefaults();

		if (!settingsExists)
		{
			GraphicsPreset autoPreset = GoScriptBuild.Graphics.HardwareTier.DetectPreset(); // GSB: reads the real graphics card
			Set(SharedSettingKeys.Graphics.Preset, autoPreset);

			GraphicsBenchmarker benchmarker = new();
			AddChild(benchmarker);

			GSB.Print("Graphics auto-detection selected preset: " + autoPreset);
			Entry?.NetworkEssentialsReady += () => SetupBenchmark(benchmarker);
		}
		else
		{
			GraphicsPresetManager.ApplyCurrentPreset(this);
		}

		RenderingMethodOption renderingMethod = Get<RenderingMethodOption>(SharedSettingKeys.Graphics.RenderingMethod);
		RenderingDeviceSwitcher.Switch(GoScriptBuild.Graphics.AutoRenderer.Resolve(renderingMethod)); // GSB: Auto picks by hardware

		if (!settingsExists)
			QueueSave();
	}

	private void MigrateRenderingMethod()
	{
		if (FileAccess.FileExists(RenderingMethodMigrationPath))
		{
			return;
		}

		try
		{
			if (_values.TryGetValue(SharedSettingKeys.Graphics.RenderingMethod, out object? rawValue))
			{
				RenderingMethodOption renderingMethod = (RenderingMethodOption)ClientSettingsRegistry.Definitions[SharedSettingKeys.Graphics.RenderingMethod].ConvertToType(rawValue);
				GSB.Print("Current rendering method: " + renderingMethod);
				if (renderingMethod == RenderingMethodOption.Standard)
				{
					Set(SharedSettingKeys.Graphics.RenderingMethod, RenderingMethodOption.Auto);
					GSB.Print("Migrated rendering method setting to Auto");
				}
				else
				{
					GSB.Print("No migration needed for rendering method");
				}
			}

			using var file = FileAccess.Open(RenderingMethodMigrationPath, FileAccess.ModeFlags.Write);
			file.StoreString(Globals.AppVersion);
		}
		catch (Exception e)
		{
			GSB.PrintErr("Failed to migrate rendering method setting: " + e);
		}
	}

	private void SetupBenchmark(GraphicsBenchmarker benchmarker)
	{
		World? world = World.Current;
		if (world == null)
		{
			GSB.PrintErr("Cannot profile graphics because there is no world");
			return;
		}

		void StartProfile()
		{
			GraphicsPreset current = Get<GraphicsPreset>(SharedSettingKeys.Graphics.Preset);
			if (current == GraphicsPreset.Custom)
			{
				benchmarker.QueueFree();
				return;
			}

			GSB.Print("Starting graphics benchmark...");
			benchmarker.Start();
			benchmarker.Finished += (avgFps) =>
			{
				GSB.Print($"Graphics benchmark finished. Average FPS: {avgFps}");
				if (avgFps <= 40f)
				{
					GraphicsPreset lower = current switch
					{
						GraphicsPreset.Ultra => GraphicsPreset.High,
						GraphicsPreset.High => GraphicsPreset.Medium,
						GraphicsPreset.Medium => GraphicsPreset.Low,
						GraphicsPreset.Low => GraphicsPreset.VeryLow,
						_ => current
					};
					Set(SharedSettingKeys.Graphics.Preset, lower);
				}
				else if (avgFps >= 55f)
				{
					GraphicsPreset higher = current switch
					{
						GraphicsPreset.VeryLow => GraphicsPreset.Low,
						GraphicsPreset.Low => GraphicsPreset.Medium,
						GraphicsPreset.Medium => GraphicsPreset.High,
						_ => current
					};
					Set(SharedSettingKeys.Graphics.Preset, higher);
				}
				benchmarker.QueueFree();
			};
		}

		if (world.IsLoaded)
			StartProfile();
		else
			world.Loaded.Connect(StartProfile);
	}

	protected override void OnAfterSet(string key, object normalizedValue)
	{
		GraphicsPresetManager.HandlePresetChange(this, key, normalizedValue);
	}
}
