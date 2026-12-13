// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GoScriptBuild.Creator.UI;

/// <summary>Animation browsing never instantiates a world character or drives scene Animators.</summary>
public sealed partial class AnimationBrowserDock : VBoxContainer
{
	private AnimationPlayer? _player;
	private Skeleton3D? _skeleton;
	private SubViewport _viewport = null!;
	private ItemList _list = null!;
	private LineEdit _search = null!;
	private Label _status = null!;
	private HSlider _timeline = null!;
	private OptionButton _targets = null!;
	private readonly List<Animator> _animators = [];
	private readonly Dictionary<string, GsbAnimFile> _imports = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, string> _importKeys = new(StringComparer.Ordinal);
	private string[] _visibleKeys = [];
	private string _selected = "";
	private string _skeletonPath = "";
	private bool _updatingTime;
	internal string[] VisibleClipKeys => [.. _visibleKeys];
	internal AnimationPlayer? PreviewPlayer => _player;

	internal static string[] FilterClips(AnimationPlayer player, string query) => player.GetAnimationList()
		.Where(key => key.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase))
		.OrderBy(key => key, StringComparer.OrdinalIgnoreCase).ThenBy(key => key, StringComparer.Ordinal).ToArray();

	public override void _Ready()
	{
		SizeFlagsHorizontal = SizeFlags.ExpandFill;
		SizeFlagsVertical = SizeFlags.ExpandFill;
		_search = new() { PlaceholderText = "Search every rig clip and library..." };
		AddChild(_search);
		_search.TextChanged += _ => RefreshClips();
		SubViewportContainer container = new()
		{
			Stretch = true, CustomMinimumSize = new Vector2(240, 220), SizeFlagsVertical = SizeFlags.ExpandFill
		};
		AddChild(container);
		_viewport = new()
		{
			OwnWorld3D = true, Size = new Vector2I(360, 260),
			RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible
		};
		container.AddChild(_viewport);
		_list = new() { CustomMinimumSize = new Vector2(0, 140), SizeFlagsVertical = SizeFlags.ExpandFill };
		AddChild(_list);
		_list.ItemSelected += index => Preview(_visibleKeys[(int)index]);
		_timeline = new() { MinValue = 0, MaxValue = 1, Step = 0.001 };
		AddChild(_timeline);
		_timeline.ValueChanged += value =>
		{
			if (!_updatingTime && _player != null && _selected.Length != 0)
			{
				if (_player.CurrentAnimation != _selected) _player.Play(_selected);
				_player.Pause();
				_player.Seek(value, true);
			}
		};
		HBoxContainer transport = new();
		AddChild(transport);
		AddButton(transport, "Play", () => { if (_selected.Length != 0) _player?.Play(_selected); });
		AddButton(transport, "Pause", () => _player?.Pause());
		AddButton(transport, "Stop", () => { _player?.Stop(); _skeleton?.ResetBonePoses(); SetTime(0); });
		SpinBox speed = new() { MinValue = 0.1, MaxValue = 3, Step = 0.1, Value = 1, Suffix = "x" };
		transport.AddChild(speed);
		speed.ValueChanged += value => { if (_player != null) _player.SpeedScale = (float)value; };
		CheckButton loop = new() { Text = "Loop preview" };
		transport.AddChild(loop);
		loop.Toggled += enabled =>
		{
			_loop = enabled;
			if (_player != null && _selected.Length != 0)
				_player.GetAnimation(_selected).LoopMode = enabled ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
		};

		FileDialog dialog = new()
		{
			Access = FileDialog.AccessEnum.Filesystem, FileMode = FileDialog.FileModeEnum.OpenFile,
			UseNativeDialog = true, Filters = ["*.gsbanim,*.anim,*.glb,*.gltf;Skeletal animations"]
		};
		AddChild(dialog);
		dialog.FileSelected += ImportClip;
		HBoxContainer imports = new();
		AddChild(imports);
		AddButton(imports, "Import Clips", () => dialog.PopupCentered(new Vector2I(800, 550)));
		AddButton(imports, "Refresh Targets", RefreshTargets);
		_targets = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		AddChild(_targets);
		HBoxContainer storage = new();
		AddChild(storage);
		AddButton(storage, "Store on Animator", StoreOnAnimator);
		AddButton(storage, "Load From Animator", LoadFromAnimator);
		_status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
		AddChild(_status);
		try { BuildPreview(); RefreshTargets(); RefreshClips(); }
		catch (Exception exception) { _status.Text = "Preview unavailable: " + exception.Message; }
	}

	private bool _loop;

	private static void AddButton(Node parent, string text, Action action)
	{
		Button button = new() { Text = text };
		parent.AddChild(button);
		button.Pressed += action;
	}

	private void BuildPreview()
	{
		PackedScene scene = GD.Load<PackedScene>("res://assets/goscriptbuild/avatar/gsb_rigged_avatar.glb")
			?? throw new InvalidOperationException("Bundled avatar scene is missing.");
		Node3D rig = scene.Instantiate<Node3D>();
		_viewport.AddChild(rig);
		foreach (AnimationPlayer player in AnimationClipImporter.FindPlayers(rig)) player.Stop();
		_player = AnimationClipImporter.FindPlayers(rig).FirstOrDefault()
			?? throw new InvalidOperationException("Bundled rig has no AnimationPlayer.");
		foreach (StringName name in _player.GetAnimationLibraryList())
		{
			AnimationLibrary library = (AnimationLibrary)_player.GetAnimationLibrary(name).DuplicateDeep();
			_player.RemoveAnimationLibrary(name);
			_player.AddAnimationLibrary(name, library);
		}
		_skeleton = FindSkeleton(rig) ?? throw new InvalidOperationException("Bundled rig has no skeleton.");
		Node root = _player.GetNode(_player.RootNode);
		_skeletonPath = root.GetPathTo(_skeleton).ToString();
		_player.AnimationFinished += _ =>
		{
			if (_loop && _selected.Length != 0) _player?.Play(_selected);
		};
		Camera3D camera = new() { Position = new Vector3(3, 1.5f, 4), Current = true };
		_viewport.AddChild(camera);
		camera.LookAt(new Vector3(0, 1, 0));
		DirectionalLight3D light = new() { RotationDegrees = new Vector3(-35, -30, 0), LightEnergy = 1.5f };
		_viewport.AddChild(light);
		WorldEnvironment environment = new()
		{
			Environment = new Godot.Environment
			{
				BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.08f, 0.09f, 0.12f),
				AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.6f
			}
		};
		_viewport.AddChild(environment);
	}

	internal static Skeleton3D? FindSkeleton(Node root)
	{
		if (root is Skeleton3D skeleton) return skeleton;
		foreach (Node child in root.GetChildren())
		{
			Skeleton3D? found = FindSkeleton(child);
			if (found != null) return found;
		}
		return null;
	}

	private string[] BoneNames() => _skeleton == null ? [] : Enumerable.Range(0, _skeleton.GetBoneCount())
		.Select(index => _skeleton.GetBoneName(index).ToString()).ToArray();

	private void RefreshClips()
	{
		if (_player == null) return;
		string query = _search.Text.Trim();
		_visibleKeys = FilterClips(_player, "").Where(key => key.Contains(query, StringComparison.OrdinalIgnoreCase) ||
			(_importKeys.TryGetValue(key, out string? name) && name.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
		_list.Clear();
		foreach (string key in _visibleKeys)
		{
			int item = _list.AddItem(_importKeys.TryGetValue(key, out string? name) ? "Imported/" + name : key);
			_list.SetItemTooltip(item, key);
		}
		_status.Text = $"{_visibleKeys.Length} / {_player.GetAnimationList().Length} clips. Preview is isolated from the scene.";
	}

	internal void Preview(string key)
	{
		if (_player == null || !_player.HasAnimation(key)) return;
		_player.Stop();
		_skeleton?.ResetBonePoses();
		_selected = key;
		_timeline.MaxValue = _player.GetAnimation(key).Length;
		_player.GetAnimation(key).LoopMode = _loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
		_player.Play(key);
		_player.Seek(0, true);
		_status.Text = $"{(_importKeys.TryGetValue(key, out string? name) ? name : key)} | {_timeline.MaxValue:F3}s";
	}

	private void ImportClip(string path)
	{
		if (_player == null || _skeleton == null) return;
		try
		{
			GsbAnimFile[] clips = AnimationClipImporter.Read(path, BoneNames());
			foreach (GsbAnimFile clip in clips)
				if (_imports.ContainsKey(clip.AnimationName) || _player.HasAnimation(clip.AnimationName))
					throw new InvalidOperationException($"Duplicate animation name: {clip.AnimationName}.");
			if (_imports.Count + clips.Length > 64) throw new InvalidOperationException("At most 64 imported clips are supported per Animator.");
			foreach (GsbAnimFile clip in clips) AddImportedClip(clip);
			RefreshClips();
			_status.Text = $"Imported {clips.Length} clip(s). Store on an Animator, then save the world to keep them offline.";
		}
		catch (Exception exception) { _status.Text = "Import rejected: " + exception.Message; }
	}

	private void AddImportedClip(GsbAnimFile clip)
	{
		string libraryName = "Imported_" + Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(clip.AnimationName));
		AnimationLibrary library = new();
		library.AddAnimation("clip", clip.CreateAnimation(_skeletonPath));
		_player!.AddAnimationLibrary(libraryName, library);
		_imports.Add(clip.AnimationName, clip);
		_importKeys.Add(libraryName + "/clip", clip.AnimationName);
	}

	private void RefreshTargets()
	{
		_animators.Clear();
		_targets.Clear();
		World? world = World.Current;
		if (world == null) return;
		foreach (Animator animator in world.GetDescendants().OfType<Animator>())
		{
			_animators.Add(animator);
			_targets.AddItem($"{animator.Parent?.Name}/{animator.Name}");
		}
	}

	private Animator? Target() => _targets.Selected >= 0 && _targets.Selected < _animators.Count ? _animators[_targets.Selected] : null;

	private void StoreOnAnimator()
	{
		Animator? animator = Target();
		if (animator == null) { _status.Text = "Select an Animator in an open world first."; return; }
		try
		{
			animator.StoreCustomAnimations([.. _imports.Values]);
			_status.Text = $"Stored {_imports.Count} clip(s) on {animator.Name}. Save the world to persist embedded clips.";
		}
		catch (Exception exception) { _status.Text = "Store rejected: " + exception.Message; }
	}

	private void LoadFromAnimator()
	{
		Animator? animator = Target();
		if (animator == null || _player == null) return;
		try
		{
			GsbAnimFile[] clips = [.. animator.CustomAnimations.Values];
			foreach (GsbAnimFile clip in clips)
			{
				if (!clip.TryValidate(BoneNames(), out string error)) throw new InvalidOperationException(error);
			}
			foreach (GsbAnimFile clip in clips)
				if (!_imports.ContainsKey(clip.AnimationName)) AddImportedClip(clip);
			RefreshClips();
		}
		catch (Exception exception) { _status.Text = "Load rejected: " + exception.Message; }
	}

	private void SetTime(double value)
	{
		_updatingTime = true;
		_timeline.Value = value;
		_updatingTime = false;
	}

	public override void _Process(double delta)
	{
		if (_player != null && _player.IsPlaying()) SetTime(_player.CurrentAnimationPosition);
	}

	public override void _ExitTree()
	{
		_player?.Stop();
		// All preview nodes and their World3D are children of this dock, not the edited world.
		_player = null;
		_skeleton = null;
		_viewport?.QueueFree();
		_imports.Clear();
		_importKeys.Clear();
	}
}
