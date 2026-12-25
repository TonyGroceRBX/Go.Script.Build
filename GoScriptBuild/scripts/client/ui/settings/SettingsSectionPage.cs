using Godot;
using GoScriptBuild.Client.Settings;
using GoScriptBuild.Shared.Settings;
using System.Linq;

namespace GoScriptBuild.Client.UI;

public sealed partial class SettingsSectionPage : VBoxContainer
{
	public string SectionKey { get; set; } = "";

	public override void _Ready()
	{
		SizeFlagsHorizontal = SizeFlags.ExpandFill;
		SizeFlagsVertical = SizeFlags.ExpandFill;
		AddThemeConstantOverride("separation", 12);

		Build();
		if (SectionKey == "general") GoScriptBuild.Viewing.ViewerContent.Changed += Rebuild; // GSB: the blood and gore rows come and go with the account
		base._Ready();
	}

	public override void _ExitTree()
	{
		GoScriptBuild.Viewing.ViewerContent.Changed -= Rebuild;
		base._ExitTree();
	}

	// GSB: which rows a page has can change while it is open (signing in or out).
	private void Rebuild() => Callable.From(() =>
	{
		if (!IsInsideTree()) return;
		foreach (Node child in GetChildren()) { RemoveChild(child); child.QueueFree(); }
		Build();
	}).CallDeferred();

	private void Build()
	{
		var defs = ClientSettingsRegistry.Definitions.Values.Where(x => x.SectionKey == SectionKey).ToArray();

		foreach (var def in defs)
		{
			if (def.IsAdvanced && !ClientSettingsService.Instance.Get<bool>(ClientSettingKeys.Advanced.ShowAdvancedSettings))
			{
				continue;
			}

			if (!def.IsSupported)
			{
				continue;
			}

			SettingRow row = new()
			{
				Definition = def,
				Context = ClientSettingsService.Instance
			};

			AddChild(row);
		}

		if (SectionKey == "advanced")
		{
			AddChild(new HSeparator());
			AddChild(GD.Load<PackedScene>("res://scenes/shared/settings/licenses_row.tscn").Instantiate<UIViewLicensesRow>());
		}
	}
}
