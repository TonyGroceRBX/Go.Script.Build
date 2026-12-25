// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Collections.Generic;

namespace GoScriptBuild.Shared.Settings;

public static class SharedSettingsRegistry
{
	public static readonly IReadOnlyDictionary<string, SettingDef> Definitions = Build();

	public static bool IsSupported(string key) => Definitions[key].IsSupported;

	private static bool IsForwardPlus()
	{
		return !Globals.IsMobileBuild && Globals.RenderingMethod == "forward_plus";
	}

	private static bool SupportsSsao()
	{
		return !Globals.IsMobileBuild && Globals.RenderingMethod != "mobile";
	}

	public static void AddSharedTo(Dictionary<string, SettingDef> target)
	{
		foreach (var pair in Definitions)
			target[pair.Key] = pair.Value;
	}

	private static Dictionary<string, SettingDef> Build()
	{
		var defs = new Dictionary<string, SettingDef>
		{
			{
				SharedSettingKeys.Display.Fullscreen,
				new SettingDef<bool>
				{
					Key = SharedSettingKeys.Display.Fullscreen,
					SectionKey = "display",
					Label = "Fullscreen",
					Description = "Fill the whole screen with the game. Off shows it in a window you can move and resize.",
					ValueKind = SettingValueKind.Bool,
					ControlKind = SettingControlKind.Toggle,
					DefaultValue = false
				}
			},
			{
				SharedSettingKeys.Display.VSync,
				new SettingDef<bool>
				{
					Key = SharedSettingKeys.Display.VSync,
					SectionKey = "display",
					Label = "V-Sync",
					Description = "Wait for your screen before showing each frame. Stops tearing lines when the camera moves; can add a little input delay.",
					ValueKind = SettingValueKind.Bool,
					ControlKind = SettingControlKind.Toggle,
					DefaultValue = true
				}
			},
			{
				SharedSettingKeys.Display.FpsPreset,
				new SettingDef<FpsPreset>
				{
					Key = SharedSettingKeys.Display.FpsPreset,
					SectionKey = "display",
					Label = "FPS Preset",
					Description = "How many frames per second the game may draw. Lower saves power and heat on laptops.\nWith V-Sync on, the game never goes above your screen's refresh rate.",
					ValueKind = SettingValueKind.Enum,
					ControlKind = SettingControlKind.Dropdown,
					DefaultValue = FpsPreset.Custom,
					Options =
					[
						new() { Value = FpsPreset.Custom, Label = "Custom" },
						new() { Value = FpsPreset.Reduced, Label = "Reduced (30)" },
						new() { Value = FpsPreset.Standard, Label = "Standard (60)" },
						new() { Value = FpsPreset.Extended, Label = "Extended (90)" },
						new() { Value = FpsPreset.Smooth, Label = "Smooth (120)" },
						new() { Value = FpsPreset.Slick, Label = "Slick (144)" },
						new() { Value = FpsPreset.Fluid, Label = "Fluid (240)" },
						new() { Value = FpsPreset.Limitless, Label = "Limitless" },
					]
				}
			},
			{
				SharedSettingKeys.Display.FpsCap,
				new SettingDef<int>
				{
					Key = SharedSettingKeys.Display.FpsCap,
					SectionKey = "display",
					Label = "FPS Cap",
					Description = "The highest frames per second the game draws (0 = no limit). A cap a little under your screen's refresh rate feels smooth and keeps your PC cooler.",
					ValueKind = SettingValueKind.Int,
					ControlKind = SettingControlKind.Slider,
					DefaultValue = 0,
					MinValue = 0,
					MaxValue = 360,
					Step = 6,
					Conditions = [
						new SettingCondition<FpsPreset>() {
							Target = SharedSettingKeys.Display.FpsPreset,
							Predicate = x => x == FpsPreset.Custom
						}
					]
				}
			},
			{
				SharedSettingKeys.Graphics.Preset,
				new SettingDef<GraphicsPreset>
				{
					Key = SharedSettingKeys.Graphics.Preset,
					SectionKey = "graphics",
					Label = "Graphics Preset",
					Description = "Sets every option below at once. Very Low is for very old PCs: a sharp picture with a short view and plain surfaces. Low suits older or built-in graphics, Medium most laptops, High and Ultra gaming graphics cards.\nThe first start picks one for your PC; changing any single option makes it Custom.",
					ValueKind = SettingValueKind.Enum,
					ControlKind = SettingControlKind.Dropdown,
					DefaultValue = GraphicsPreset.Medium,
					Options =
					[
						new() { Value = GraphicsPreset.VeryLow, Label = "Very Low (old PCs)" },
						new() { Value = GraphicsPreset.Low, Label = "Low" },
						new() { Value = GraphicsPreset.Medium, Label = "Medium" },
						new() { Value = GraphicsPreset.High, Label = "High" },
						new() { Value = GraphicsPreset.Ultra, Label = "Ultra" },
						new() { Value = GraphicsPreset.Photo, Label = "Photo" },
						new() { Value = GraphicsPreset.Custom, Label = "Custom" },
					]
				}
			},
			{
				SharedSettingKeys.Graphics.RenderingMethod,
				new SettingDef<RenderingMethodOption>
				{
					Key = SharedSettingKeys.Graphics.RenderingMethod,
					SectionKey = "graphics",
					Label = "Rendering Method",
					Description = "How the game draws. Auto picks for your PC.\nStandard: best looks and AMD FSR, needs a good graphics card (Vulkan).\nPerformance: lighter Vulkan renderer.\nCompatibility: OpenGL, runs on almost any PC. Changing this restarts the game.",
					ValueKind = SettingValueKind.Enum,
					ControlKind = SettingControlKind.Dropdown,
					DefaultValue = RenderingMethodOption.Auto,
					RequiresRestart = true,
					Options =
					[
						new() { Value = RenderingMethodOption.Auto, Label = "Auto" },
						new() { Value = RenderingMethodOption.Standard, Label = "Standard" },
						new() { Value = RenderingMethodOption.Performance, Label = "Performance" },
						new() { Value = RenderingMethodOption.Compatibility, Label = "Compatibility" },
					]
				}
			},
			{
				SharedSettingKeys.Graphics.RenderScale,
				new SettingDef<float>
				{
					Key = SharedSettingKeys.Graphics.RenderScale,
					SectionKey = "graphics",
					Label = "Render Scale",
					Description = "The resolution the 3D world is drawn at, as a share of your screen. Lower is faster but softer. Menus and text always stay sharp.",
					ValueKind = SettingValueKind.Float,
					ControlKind = SettingControlKind.Slider,
					DefaultValue = 1.0f,
					MinValue = 0.2f,
					MaxValue = 1.0f,
					Step = 0.05f
				}
			},
			{
				SharedSettingKeys.Graphics.Upscaler,
				new SettingDef<UpscalerOption>
				{
					Key = SharedSettingKeys.Graphics.Upscaler,
					SectionKey = "graphics",
					Label = "Upscaler",
					Description = "How a lower 3D resolution is stretched to your screen.\nAuto: the best one your renderer supports.\nAMD FSR 2.2: rebuilds detail from earlier frames, sharpest (Standard renderer only).\nAMD FSR 1.0: upscales and sharpens each frame (Standard renderer only).\nSharpened: simple scaling plus FSR 1.0's sharpening, works on every renderer.\nOff: simple scaling.",
					ValueKind = SettingValueKind.Enum,
					ControlKind = SettingControlKind.Dropdown,
					DefaultValue = UpscalerOption.Auto,
					Options =
					[
						new() { Value = UpscalerOption.Auto, Label = "Auto (best for this renderer)" },
						new() { Value = UpscalerOption.Fsr2, Label = "AMD FSR 2.2" },
						new() { Value = UpscalerOption.Fsr1, Label = "AMD FSR 1.0" },
						new() { Value = UpscalerOption.Sharpened, Label = "Sharpened" },
						new() { Value = UpscalerOption.Off, Label = "Off" },
					]
				}
			},
			{
				SharedSettingKeys.Graphics.TargetFps,
				new SettingDef<int>
				{
					Key = SharedSettingKeys.Graphics.TargetFps,
					SectionKey = "graphics",
					Label = "Target Framerate",
					Description = "The framerate Dynamic Resolution and Auto Quality try to hold.\nMatch FPS Limit uses your FPS cap, or your screen's refresh rate when there is none.",
					ValueKind = SettingValueKind.Int,
					ControlKind = SettingControlKind.Dropdown,
					DefaultValue = 0,
					Options =
					[
						new() { Value = 0, Label = "Match FPS Limit" },
						new() { Value = 30, Label = "30" },
						new() { Value = 45, Label = "45" },
						new() { Value = 60, Label = "60" },
						new() { Value = 75, Label = "75" },
						new() { Value = 90, Label = "90" },
						new() { Value = 120, Label = "120" },
						new() { Value = 144, Label = "144" },
						new() { Value = 165, Label = "165" },
						new() { Value = 240, Label = "240" },
					]
				}
			},
			{
				SharedSettingKeys.Graphics.DynamicResolution,
				new SettingDef<bool>
				{
					Key = SharedSettingKeys.Graphics.DynamicResolution,
					SectionKey = "graphics",
					Label = "Dynamic Resolution",
					Description = "While the game runs below the target framerate, the 3D resolution drops a step at a time (never under half the screen, and less far on Low and Very Low) and climbs back when there is room. Menus stay sharp.",
					ValueKind = SettingValueKind.Bool,
					ControlKind = SettingControlKind.Toggle,
					DefaultValue = true
				}
			},
			{
				SharedSettingKeys.Graphics.AutoQuality,
				new SettingDef<bool>
				{
					Key = SharedSettingKeys.Graphics.AutoQuality,
					SectionKey = "graphics",
					Label = "Auto Quality",
					Description = "When the game is still too slow at the lowest resolution, the preset steps down one level; after 30 smooth seconds it tries one level up. Never changes Photo or Custom presets.",
					ValueKind = SettingValueKind.Bool,
					ControlKind = SettingControlKind.Toggle,
					DefaultValue = true
				}
			},
			{
				SharedSettingKeys.Graphics.Msaa,
				new SettingDef<MsaaOption>
				{
					Key = SharedSettingKeys.Graphics.Msaa,
					SupportedPredicate = () => !Globals.IsMobileBuild, // GSB: black picture on some phones, see HardwareTier.EdgeSmoothing
					SectionKey = "graphics",
					Label = "MSAA Level",
					Description = "Smooths jagged edges on 3D shapes by drawing edges more than once. 2x is light, 8x is heavy on the graphics card.",
					ValueKind = SettingValueKind.Enum,
					ControlKind = SettingControlKind.Dropdown,
					DefaultValue = MsaaOption.X2,
					Options =
					[
						new() { Value = MsaaOption.Disabled, Label = "Off" },
						new() { Value = MsaaOption.X2, Label = "2x" },
						new() { Value = MsaaOption.X4, Label = "4x" },
						new() { Value = MsaaOption.X8, Label = "8x" },
					]
				}
			},
			{
				SharedSettingKeys.Graphics.ScreenSpaceAA,
				new SettingDef<ScreenSpaceAAOption>
				{
					Key = SharedSettingKeys.Graphics.ScreenSpaceAA,
					SupportedPredicate = () => Globals.RenderingMethod != "gl_compatibility",
					SectionKey = "graphics",
					Label = "Screen Space AA",
					Description = "Smooths jagged edges after the picture is drawn. FXAA is almost free but slightly blurs; use it instead of MSAA on slower PCs.",
					ValueKind = SettingValueKind.Enum,
					ControlKind = SettingControlKind.Dropdown,
					DefaultValue = ScreenSpaceAAOption.Off,
					Options =
					[
						new() { Value = ScreenSpaceAAOption.Off, Label = "Off" },
						new() { Value = ScreenSpaceAAOption.Fxaa, Label = "FXAA" },
						new() { Value = ScreenSpaceAAOption.Smaa, Label = "SMAA" },
					]
				}
			},
			{
				SharedSettingKeys.Graphics.ShadowQuality,
				new SettingDef<ShadowQuality>
				{
					Key = SharedSettingKeys.Graphics.ShadowQuality,
					SectionKey = "graphics",
					Label = "Shadow Quality",
					Description = "How sharp shadows are. Off is the biggest speed-up on older graphics cards.",
					ValueKind = SettingValueKind.Enum,
					ControlKind = SettingControlKind.Dropdown,
					DefaultValue = ShadowQuality.Medium,
					Options =
					[
						new() { Value = ShadowQuality.Off, Label = "Off" },
						new() { Value = ShadowQuality.Low, Label = "Low" },
						new() { Value = ShadowQuality.Medium, Label = "Medium" },
						new() { Value = ShadowQuality.High, Label = "High" },
						new() { Value = ShadowQuality.Ultra, Label = "Ultra" },
					]
				}
			},
			{
				SharedSettingKeys.Graphics.ShadowDistance,
				new SettingDef<float>
				{
					Key = SharedSettingKeys.Graphics.ShadowDistance,
					SectionKey = "graphics",
					Label = "Shadow Distance",
					Description = "How far away objects still cast shadows, in studs. Shorter is faster.",
					ValueKind = SettingValueKind.Float,
					ControlKind = SettingControlKind.Slider,
					DefaultValue = 1000f,
					MinValue = 5f,
					MaxValue = 1250f,
					Step = 5f
				}
			},
			{
				SharedSettingKeys.PostProcessing.Glow,
				new SettingDef<bool>
				{
					Key = SharedSettingKeys.PostProcessing.Glow,
					SupportedPredicate = () => !Globals.IsMobileBuild,
					SectionKey = "post_processing",
					Label = "Glow",
					Description = "Makes bright and neon surfaces glow softly. Light cost.",
					ValueKind = SettingValueKind.Bool,
					ControlKind = SettingControlKind.Toggle,
					DefaultValue = true
				}
			},
			{
				SharedSettingKeys.PostProcessing.Ssao,
				new SettingDef<bool>
				{
					Key = SharedSettingKeys.PostProcessing.Ssao,
					SupportedPredicate = SupportsSsao,
					SectionKey = "post_processing",
					Label = "SSAO",
					Description = "Adds soft shading where surfaces meet (corners, under objects). Medium cost.",
					ValueKind = SettingValueKind.Bool,
					ControlKind = SettingControlKind.Toggle,
					DefaultValue = true
				}
			},
			{
				SharedSettingKeys.PostProcessing.Ssr,
				new SettingDef<bool>
				{
					Key = SharedSettingKeys.PostProcessing.Ssr,
					SupportedPredicate = IsForwardPlus,
					SectionKey = "post_processing",
					Label = "SSR",
					Description = "Reflections on shiny floors and water, from what is on screen. High cost.",
					ValueKind = SettingValueKind.Bool,
					ControlKind = SettingControlKind.Toggle,
					DefaultValue = true
				}
			},
			{
				SharedSettingKeys.PostProcessing.Ssil,
				new SettingDef<bool>
				{
					Key = SharedSettingKeys.PostProcessing.Ssil,
					SupportedPredicate = IsForwardPlus,
					SectionKey = "post_processing",
					Label = "SSIL",
					Description = "Light that bounces from coloured surfaces onto nearby ones, from what is on screen. High cost.",
					ValueKind = SettingValueKind.Bool,
					ControlKind = SettingControlKind.Toggle,
					DefaultValue = true
				}
			},
			{
				SharedSettingKeys.PostProcessing.EffectsQuality,
				new SettingDef<EffectsQualityOption>
				{
					Key = SharedSettingKeys.PostProcessing.EffectsQuality,
					SupportedPredicate = SupportsSsao,
					SectionKey = "post_processing",
					Label = "Effects Quality",
					Description = "Detail of SSAO, SSIL and SSR. Lower is faster.",
					ValueKind = SettingValueKind.Enum,
					ControlKind = SettingControlKind.Dropdown,
					DefaultValue = EffectsQualityOption.Medium,
					Options =
					[
						new() { Value = EffectsQualityOption.Low, Label = "Low" },
						new() { Value = EffectsQualityOption.Medium, Label = "Medium" },
						new() { Value = EffectsQualityOption.High, Label = "High" },
					]
				}
			},
			{
				SharedSettingKeys.PostProcessing.Sdfgi,
				new SettingDef<bool>
				{
					Key = SharedSettingKeys.PostProcessing.Sdfgi,
					SupportedPredicate = IsForwardPlus,
					SectionKey = "post_processing",
					Label = "SDFGI",
					Description = "Real-time bounced light across the whole world (Standard renderer). Very high cost; for strong graphics cards.",
					ValueKind = SettingValueKind.Bool,
					ControlKind = SettingControlKind.Toggle,
					DefaultValue = true
				}
			},
			{
				SharedSettingKeys.PostProcessing.NormalMaps,
				new SettingDef<bool>
				{
					Key = SharedSettingKeys.PostProcessing.NormalMaps,
					SupportedPredicate = () => !Globals.IsMobileBuild,
					SectionKey = "post_processing",
					Label = "Normal Maps",
					Description = "Fine surface detail on part materials (bumps on brick, grain on wood). Low cost; off makes surfaces flat.",
					ValueKind = SettingValueKind.Bool,
					ControlKind = SettingControlKind.Toggle,
					DefaultValue = true
				}
			},
			{
				SharedSettingKeys.PostProcessing.SdfgiCellSize,
				new SettingDef<float>
				{
					Key = SharedSettingKeys.PostProcessing.SdfgiCellSize,
					SupportedPredicate = IsForwardPlus,
					IsAdvanced = true,
					SectionKey = "post_processing",
					Label = "SDFGI Cell Size",
					Description = "Size of the bounced-light grid. Larger cells are faster but less detailed.",
					ValueKind = SettingValueKind.Float,
					ControlKind = SettingControlKind.Slider,
					DefaultValue = 0.8f,
					MinValue = 0.2f,
					MaxValue = 2f,
					Step = 0.1f
				}
			},
			{
				SharedSettingKeys.PostProcessing.SdfgiCascades,
				new SettingDef<int>
				{
					Key = SharedSettingKeys.PostProcessing.SdfgiCascades,
					SupportedPredicate = IsForwardPlus,
					IsAdvanced = true,
					SectionKey = "post_processing",
					Label = "SDFGI Cascades",
					Description = "How many distance rings bounced light covers. Fewer is faster but ends sooner.",
					ValueKind = SettingValueKind.Int,
					ControlKind = SettingControlKind.Slider,
					DefaultValue = 6,
					MinValue = 1,
					MaxValue = 8,
					Step = 1
				}
			},
			{
				SharedSettingKeys.PostProcessing.SsilRadius,
				new SettingDef<float>
				{
					Key = SharedSettingKeys.PostProcessing.SsilRadius,
					SupportedPredicate = IsForwardPlus,
					IsAdvanced = true,
					SectionKey = "post_processing",
					Label = "SSIL Radius",
					Description = "How far SSIL bounced light reaches, in studs. Smaller is faster.",
					ValueKind = SettingValueKind.Float,
					ControlKind = SettingControlKind.Slider,
					DefaultValue = 10f,
					MinValue = 1f,
					MaxValue = 50f,
					Step = 1f
				}
			},
			{
				SharedSettingKeys.Advanced.AssetQueue,
				new SettingDef<int>
				{
					Key = SharedSettingKeys.Advanced.AssetQueue,
					SectionKey = "advanced",
					Label = "Asset Queue",
					Description = "How many models, sounds and pictures load at the same time. Higher loads worlds faster but may stutter on slower PCs or connections.",
					ValueKind = SettingValueKind.Int,
					ControlKind = SettingControlKind.Dropdown,
					RequiresRestart = true,
					DefaultValue = 15,
					Options =
					[
						new() { Value = 5, Label = "Lowend (5)" },
						new() { Value = 15, Label = "Default (15)" },
						new() { Value = 30, Label = "Aggressive (30)" },
						new() { Value = 60, Label = "SPEED (60)" },
					]
				}
			},
		};

		GoScriptBuild.Graphics.DrawDistanceSettings.AddTo(defs); // GSB: Draw Distance and Mesh Detail
		SettingDef.ValidateAll(defs.Values);
		return defs;
	}
}
