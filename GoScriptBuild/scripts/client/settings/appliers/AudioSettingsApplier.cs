using Godot;
using GoScriptBuild.Networking;
using GoScriptBuild.Shared.Settings;

namespace GoScriptBuild.Client.Settings.Appliers;

public sealed partial class AudioSettingsApplier : Node
{
	public override void _Ready()
	{
		ClientSettingsService.Instance.Changed += OnChanged;
		ApplyAll();
	}

	public override void _ExitTree()
	{
		ClientSettingsService.Instance?.Changed -= OnChanged;
		base._ExitTree();
	}

	private void OnChanged(SettingChangedEvent change)
	{
		switch (change.Key)
		{
			case ClientSettingKeys.General.MasterVolume:
				ApplyVolume();
				break;
			case ClientSettingKeys.General.MicVolume:
				ApplyMicVolume();
				break;
		}
	}

	private static void ApplyAll()
	{
		ApplyVolume();
		ApplyMicVolume();
	}

	private static void ApplyVolume()
	{
		float volume = ClientSettingsService.Instance.Get<float>(ClientSettingKeys.General.MasterVolume);
		AudioServer.SetBusVolumeDb(0, Mathf.LinearToDb(volume / 100f));
	}

	private static void ApplyMicVolume()
	{
		float volume = ClientSettingsService.Instance.Get<float>(ClientSettingKeys.General.MicVolume);
		var tree = Engine.GetMainLoop() as SceneTree;
		var mgr = tree?.Root?.GetNodeOrNull<GoScriptBuild.Networking.EOSNetworkManager>("EOSNetworkManager");
		mgr?.SetMicVolume(volume / 100f);
	}
}
