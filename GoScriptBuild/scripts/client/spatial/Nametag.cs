// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Networking;

namespace GoScriptBuild.Client;

public partial class Nametag : Node3D
{
	private static readonly StringName _valueParam = "value";

	[Export] private Label3D _titleLabel = null!;
	[Export] private Label3D _outlineLabel = null!;
	[Export] private MeshInstance3D _healthBar = null!;

	public NPC Target = null!;

	private ShaderMaterial? _healthBarMat;
	private float _healthBarValue = -1;

	public override void _EnterTree()
	{
		_healthBarMat ??= (ShaderMaterial)_healthBar.GetActiveMaterial(0).Duplicate();
		_healthBar.MaterialOverride = _healthBarMat;
		Target.Renamed.Connect(UpdateNameTag);
		UpdateNameTag();
		base._EnterTree();
	}

	public override void _ExitTree()
	{
		Target.Renamed.Disconnect(UpdateNameTag);
		base._ExitTree();
	}

	private string _baseName = "";

	public override void _Process(double delta)
	{
		var mgr = GetNodeOrNull<EOSNetworkManager>("/root/EOSNetworkManager");
		int level = 0;
		if (mgr != null)
		{
			bool isLocal = Target is Player plr && plr.IsLocal;
			string name = isLocal ? mgr.LocalPlayerName : Target.Name;
			level = mgr.GetPlayerVoiceLevel(name);
		}
		string suffix = level switch
		{
			3 => " .!!!",
			2 => " .!!",
			1 => " .!",
			_ => ""
		};
		var fullText = _baseName + suffix;
		if (_titleLabel.Text != fullText) { _titleLabel.Text = _outlineLabel.Text = fullText; }
	}

	public void UpdateNameTag()
	{
		Visible = Target.UseNametag && Target.NametagVisibleRadius > 0 && !(Target is Player plr && plr.IsLocal);
		_baseName = Target.DisplayName != string.Empty ? Target.DisplayName : Target.Name;
		// Website role and Builders Pass show as a name colour, so players spot staff and
		// members in game without opening the player list.
		_titleLabel.Modulate = Target is Player player ? Player.GetNametagColor(player) : Colors.White;
		_titleLabel.Text = _outlineLabel.Text = _baseName;
		_titleLabel.VisibilityRangeEnd = _outlineLabel.VisibilityRangeEnd = _healthBar.VisibilityRangeEnd = Target.NametagVisibleRadius;
		_healthBar.Visible = Target.Health < Target.MaxHealth;
		float health = Target.MaxHealth > 0 ? Target.Health / Target.MaxHealth : 1;
		if (_healthBar.Visible && health != _healthBarValue)
		{
			_healthBarValue = health;
			_healthBarMat!.SetShaderParameter(_valueParam, health);
		}
		_titleLabel.Offset = _outlineLabel.Offset = new(0, _healthBar.Visible ? 120 : 100);
	}
}
