// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Networking;
using GoScriptBuild.Shared;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace GoScriptBuild.Creator.UI;

/// <summary>
/// Creator-side Animation Editor Dock. Create, edit, preview, and save .gsbanim animations
/// for the 13 Skeleton3D bones. Uses FileDialog for Save/Load.
/// </summary>
public sealed partial class AnimationEditorDock : Control
{
	private const string AnimDir = "server_animations";
	private const string AnimExt = ".gsbanim";

	// The 13 Skeleton3D bones from the audit
	private static readonly string[] Bones = [
		"LowerTorso", "UpperTorso", "Head_2",
		"UpperArm.R", "LowerArm.R", "Hand.R",
		"UpperArm.L", "LowerArm.L", "Hand.L",
		"UpperLeg.R", "LowerLeg.R", "UpperLeg.L", "LowerLeg.L"
	];

	private OptionButton _boneSelect = null!;
	private HSlider _rotX = null!;
	private HSlider _rotY = null!;
	private HSlider _rotZ = null!;
	private HSlider _timeline = null!;
	private Button _btnPlay = null!;
	private Button _btnPause = null!;
	private Button _btnLoop = null!;
	private Button _btnAddKey = null!;
	private Button _btnSave = null!;
	private Button _btnLoad = null!;
	private Label _statusLabel = null!;
	private VBoxContainer _slidersContainer = null!;

	private GsbAnimFile _currentAnim = new("NewAnimation", 1f, false, []);
	private Dictionary<string, List<BoneKeyframe>> _boneTracks = [];
	private string _selectedBone = "";
	private float _playPosition = 0f;
	private bool _isPlaying = false;
	private bool _loop = false;
	private double _lastPlayTime = 0;

	private FileDialog? _fileDialog;
	private Action<string[]>? _fileCallback;

	public override void _Ready()
	{
		base._Ready();
		BuildUI();
		_selectedBone = Bones[0];
		_boneSelect.Selected = 0;
		RefreshBoneSliders();
		UpdateTimelineRange();
		Status("Ready");
	}

	private void BuildUI()
	{
		Name = "AnimationEditorDock";
		SizeFlagsHorizontal = SizeFlags.ExpandFill;
		SizeFlagsVertical = SizeFlags.ExpandFill;

		var root = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
		AddChild(root);

		// Header
		var header = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		var title = new Label { Text = "Animation Editor (.gsbanim)", SizeFlagsHorizontal = SizeFlags.ExpandFill };
		title.AddThemeFontSizeOverride("font_size", 16);
		header.AddChild(title);
		_statusLabel = new Label { Text = "Ready" };
		header.AddChild(_statusLabel);
		root.AddChild(header);

		// Bone selector
		var boneRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		boneRow.AddChild(new Label { Text = "Bone: " });
		_boneSelect = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		foreach (string bone in Bones)
			_boneSelect.AddItem(bone);
		_boneSelect.ItemSelected += OnBoneSelected;
		boneRow.AddChild(_boneSelect);
		var btnRefresh = new Button { Text = "Refresh" };
		btnRefresh.Pressed += RefreshBoneSliders;
		boneRow.AddChild(btnRefresh);
		root.AddChild(boneRow);

		// Rotation sliders
		_slidersContainer = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_slidersContainer.AddChild(MakeSliderRow("Rotation X", -180f, 180f, 0f, v => _rotX.Value = v));
		_slidersContainer.AddChild(MakeSliderRow("Rotation Y", -180f, 180f, 0f, v => _rotY.Value = v));
		_slidersContainer.AddChild(MakeSliderRow("Rotation Z", -180f, 180f, 0f, v => _rotZ.Value = v));
		root.AddChild(_slidersContainer);

		// Timeline
		var timelineRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		timelineRow.AddChild(new Label { Text = "Time: " });
		_timeline = new HSlider { SizeFlagsHorizontal = SizeFlags.ExpandFill, MinValue = 0, MaxValue = 100, Step = 0.1f };
		_timeline.ValueChanged += OnTimelineChanged;
		timelineRow.AddChild(_timeline);
		var timeLabel = new Label { Text = "0.00" };
		_timeline.ValueChanged += v => timeLabel.Text = $"{v:F2}";
		timelineRow.AddChild(timeLabel);
		root.AddChild(timelineRow);

		// Playback controls
		var playRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_btnPlay = new Button { Text = "Play" };
		_btnPlay.Pressed += OnPlay;
		_btnPause = new Button { Text = "Pause" };
		_btnPause.Pressed += OnPause;
		_btnLoop = new Button { Text = "Loop: Off", ToggleMode = true };
		_btnLoop.Toggled += OnLoopToggled;
		_btnAddKey = new Button { Text = "Add Keyframe" };
		_btnAddKey.Pressed += OnAddKeyframe;
		playRow.AddChild(_btnPlay);
		playRow.AddChild(_btnPause);
		playRow.AddChild(_btnLoop);
		playRow.AddChild(_btnAddKey);
		root.AddChild(playRow);

		// Save/Load
		var fileRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_btnSave = new Button { Text = "Save .gsbanim" };
		_btnSave.Pressed += OnSave;
		_btnLoad = new Button { Text = "Load .gsbanim" };
		_btnLoad.Pressed += OnLoad;
		fileRow.AddChild(_btnSave);
		fileRow.AddChild(_btnLoad);
		root.AddChild(fileRow);

		// Initialize file dialog
		_fileDialog = new FileDialog
		{
			Access = FileDialog.AccessEnum.Filesystem,
			FileMode = FileDialog.FileModeEnum.SaveFile,
			UseNativeDialog = true,
			CurrentDir = ProjectSettings.GlobalizePath($"res://{AnimDir}")
		};
		_fileDialog.FileSelected += path =>
		{
			if (path.EndsWith(AnimExt, StringComparison.OrdinalIgnoreCase))
				SaveToFile(path);
			else
				SaveToFile(path + AnimExt);
			_fileCallback?.Invoke([path]);
			_fileCallback = null;
		};
		_fileDialog.Canceled += () => { _fileCallback = null; };
		AddChild(_fileDialog);
	}

	private HBoxContainer MakeSliderRow(string labelText, float min, float max, float def, Action<float> onValueChanged)
	{
		var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		var label = new Label { Text = labelText };
		var slider = new HSlider { MinValue = min, MaxValue = max, Value = def, SizeFlagsHorizontal = SizeFlags.ExpandFill, Step = 1f };
		slider.ValueChanged += v =>
		{
			float fv = (float)v;
			onValueChanged(fv);
			UpdateKeyframeForSelectedBone(fv);
		};
		var valueLabel = new Label { Text = def.ToString("F1") };
		slider.ValueChanged += v => valueLabel.Text = $"{(float)v:F1}";
		row.AddChild(label);
		row.AddChild(slider);
		row.AddChild(valueLabel);

		// Store slider references
		if (labelText == "Rotation X") _rotX = slider;
		else if (labelText == "Rotation Y") _rotY = slider;
		else if (labelText == "Rotation Z") _rotZ = slider;

		return row;
	}

	private void OnBoneSelected(long idx)
	{
		_selectedBone = Bones[(int)idx];
		RefreshBoneSliders();
		Status($"Selected: {_selectedBone}");
	}

	private void RefreshBoneSliders()
	{
		if (!_boneTracks.TryGetValue(_selectedBone, out List<BoneKeyframe>? keys) || keys.Count == 0)
		{
			_rotX.Value = 0;
			_rotY.Value = 0;
			_rotZ.Value = 0;
			return;
		}

		// Use the keyframe closest to current timeline position
		float time = (float)_timeline.Value;
		BoneKeyframe? closest = null;
		foreach (var kf in keys)
		{
			if (closest == null || Math.Abs(kf.Time - time) < Math.Abs(closest.Time - time))
				closest = kf;
		}

		if (closest != null)
		{
			Quaternion q = closest.ToQuaternion();
			Vector3 euler = q.GetEuler();
			_rotX.Value = euler.X;
			_rotY.Value = euler.Y;
			_rotZ.Value = euler.Z;
		}
	}

	private void UpdateKeyframeForSelectedBone(float value)
	{
		// This is called when any slider changes; update the relevant axis
		// We need to know which slider triggered - store the last touched
		// For simplicity, update all three from current slider values
		float rx = (float)_rotX.Value;
		float ry = (float)_rotY.Value;
		float rz = (float)_rotZ.Value;
		float time = (float)_timeline.Value;

		if (!_boneTracks.TryGetValue(_selectedBone, out List<BoneKeyframe>? keys))
		{
			keys = [];
			_boneTracks[_selectedBone] = keys;
		}

		// Remove existing keyframe at this time (approx)
		keys.RemoveAll(kf => Math.Abs(kf.Time - time) < 0.01f);

		Quaternion q = Quaternion.FromEuler(new Vector3(rx, ry, rz));
		keys.Add(new BoneKeyframe(time, q));
	}

	private void OnTimelineChanged(double value)
	{
		RefreshBoneSliders();
	}

	private void UpdateTimelineRange()
	{
		float maxDur = _currentAnim.Duration;
		_timeline.MaxValue = maxDur;
		_timeline.Step = Math.Max(0.1f, maxDur / 100f);
	}

	private void OnPlay()
	{
		if (_isPlaying) return;
		_isPlaying = true;
		_playPosition = 0f;
		_lastPlayTime = Time.GetTicksMsec() / 1000.0;
		_btnPlay.Disabled = true;
		_btnPause.Disabled = false;
		Status("Playing...");
		SetProcess(true);
	}

	private void OnPause()
	{
		_isPlaying = false;
		_btnPlay.Disabled = false;
		_btnPause.Disabled = true;
		Status("Paused");
	}

	private void OnLoopToggled(bool toggled)
	{
		_loop = toggled;
		_btnLoop.Text = _loop ? "Loop: On" : "Loop: Off";
	}

	private void OnAddKeyframe()
	{
		float time = (float)_timeline.Value;
		float rx = (float)_rotX.Value;
		float ry = (float)_rotY.Value;
		float rz = (float)_rotZ.Value;

		if (!_boneTracks.TryGetValue(_selectedBone, out List<BoneKeyframe>? keys))
		{
			keys = [];
			_boneTracks[_selectedBone] = keys;
		}

		keys.RemoveAll(kf => Math.Abs(kf.Time - time) < 0.01f);
		Quaternion q = Quaternion.FromEuler(new Vector3(rx, ry, rz));
		keys.Add(new BoneKeyframe(time, q));

		UpdateAnimationData();
		Status($"Keyframe added at {time:F2}s for {_selectedBone}");
	}

	private void UpdateAnimationData()
	{
		var tracks = new List<BoneTrack>();
		foreach (var (bone, keys) in _boneTracks)
		{
			if (keys.Count == 0) continue;
			tracks.Add(new BoneTrack(bone, [.. keys]));
		}

		float duration = 0f;
		foreach (var keys in _boneTracks.Values)
		{
			foreach (var kf in keys)
				duration = Math.Max(duration, kf.Time);
		}
		if (duration == 0) duration = 1f;

		_currentAnim = new GsbAnimFile(
			_currentAnim.AnimationName,
			duration,
			_loop,
			[.. tracks]
		);
		UpdateTimelineRange();
	}

	private void OnSave()
	{
		UpdateAnimationData();
		if (_fileDialog == null) return;

		_fileDialog.FileMode = FileDialog.FileModeEnum.SaveFile;
		_fileDialog.CurrentDir = ProjectSettings.GlobalizePath($"res://{AnimDir}");
		_fileDialog.CurrentFile = _currentAnim.AnimationName + AnimExt;
		_fileDialog.PopupCentered(new Vector2I(700, 500));
		Status("Save dialog opened");
	}

	private void OnLoad()
	{
		if (_fileDialog == null) return;

		_fileDialog.FileMode = FileDialog.FileModeEnum.OpenFile;
		_fileDialog.CurrentDir = ProjectSettings.GlobalizePath($"res://{AnimDir}");
		_fileDialog.Filters = [$"*{AnimExt};GoScriptBuild Animation"];
		_fileDialog.PopupCentered(new Vector2I(700, 500));
		Status("Load dialog opened");
	}

	private void SaveToFile(string path)
	{
		try
		{
			string dir = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
				Directory.CreateDirectory(dir);

			string json = JsonSerializer.Serialize(_currentAnim, new JsonSerializerOptions { WriteIndented = true });
			File.WriteAllText(path, json);
			Status($"Saved: {path}");
		}
		catch (Exception ex)
		{
			Status($"Save error: {ex.Message}");
			GSB.PrintErr(ex);
		}
	}

	private void LoadFromFile(string path)
	{
		try
		{
			string json = File.ReadAllText(path);
			GsbAnimFile? anim = JsonSerializer.Deserialize<GsbAnimFile>(json);
			if (anim == null)
			{
				Status("Load failed: invalid file");
				return;
			}

			_currentAnim = anim;
			_boneTracks.Clear();
			foreach (var track in anim.Tracks)
				_boneTracks[track.BoneName] = [.. track.Keyframes];

			_boneSelect.Selected = Array.IndexOf(Bones, _selectedBone);
			if (_boneSelect.Selected < 0) _boneSelect.Selected = 0;
			RefreshBoneSliders();
			UpdateTimelineRange();
			Status($"Loaded: {anim.AnimationName} ({anim.Tracks.Length} tracks)");
		}
		catch (Exception ex)
		{
			Status($"Load error: {ex.Message}");
			GSB.PrintErr(ex);
		}
	}

	private void Status(string msg)
	{
		if (_statusLabel != null)
			_statusLabel.Text = msg;
	}

	public override void _Process(double delta)
	{
		base._Process(delta);

		if (!_isPlaying) return;

		double now = Time.GetTicksMsec() / 1000.0;
		double elapsed = now - _lastPlayTime;
		_lastPlayTime = now;

		_playPosition += (float)elapsed;
		if (_playPosition > _currentAnim.Duration)
		{
			if (_loop)
				_playPosition -= _currentAnim.Duration;
			else
			{
				_playPosition = _currentAnim.Duration;
				OnPause();
				return;
			}
		}

		_timeline.Value = _playPosition;
		RefreshBoneSliders();
	}

	private void OnFileSelected(string path)
	{
		if (path.EndsWith(AnimExt, StringComparison.OrdinalIgnoreCase))
			LoadFromFile(path);
		else
			LoadFromFile(path + AnimExt);
	}
}
