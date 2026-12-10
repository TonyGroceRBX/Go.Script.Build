// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using GoScriptBuild.Datamodel.Resources;
using GoScriptBuild.Networking;
using System;
using System.Collections.Generic;

namespace GoScriptBuild.Datamodel;

[Instantiable]
public sealed partial class CustomCharacterModel : CharacterModel
{
	private static readonly string[] AttachmentNames =
	[
		"HeadAttachment", "UpperTorsoAttachment", "LowerTorsoAttachment", "LeftShoulderAttachment",
		"RightShoulderAttachment", "LeftElbowAttachment", "RightElbowAttachment", "LeftHandAttachment",
		"RightHandAttachment", "LeftLegAttachment", "RightLegAttachment", "LeftKneeAttachment",
		"RightKneeAttachment", "LeftFootAttachment", "RightFootAttachment"
	];

	private MeshAsset? _modelAsset;
	private Node3D? _modelRoot;
	private AnimationPlayer? _animationPlayer;
	private readonly Dictionary<CharacterAttachmentEnum, Dynamic> _attachments = [];
	private string _idleAnimation = "Idle";
	private string _walkAnimation = "Walk";
	private string _runAnimation = "Run";
	private string _jumpAnimation = "Jump";
	private string _climbAnimation = "Climb";
	private string _currentCustomAnimation = string.Empty;
	private bool _animationOverride;
	private CharacterModelStateEnum _lastState = (CharacterModelStateEnum)(-1);

	[Editable, ScriptProperty]
	public MeshAsset? ModelAsset
	{
		get => _modelAsset;
		set
		{
			if (_modelAsset != null)
			{
				_modelAsset.ResourceLoaded -= OnModelLoaded;
				if (_modelAsset != value) _modelAsset.UnlinkFrom(this);
			}
			_modelAsset = value;
			if (_modelAsset != null)
			{
				_modelAsset.LinkTo(this);
				_modelAsset.ResourceLoaded += OnModelLoaded;
				if (_modelAsset.IsResourceLoaded && _modelAsset.Resource != null) OnModelLoaded(_modelAsset.Resource);
				else _modelAsset.QueueLoadResource();
			}
			OnPropertyChanged();
		}
	}

	[Editable, ScriptProperty]
	public string IdleAnimation { get => _idleAnimation; set { _idleAnimation = value ?? string.Empty; OnPropertyChanged(); } }

	[Editable, ScriptProperty]
	public string WalkAnimation { get => _walkAnimation; set { _walkAnimation = value ?? string.Empty; OnPropertyChanged(); } }

	[Editable, ScriptProperty]
	public string RunAnimation { get => _runAnimation; set { _runAnimation = value ?? string.Empty; OnPropertyChanged(); } }

	[Editable, ScriptProperty]
	public string JumpAnimation { get => _jumpAnimation; set { _jumpAnimation = value ?? string.Empty; OnPropertyChanged(); } }

	[Editable, ScriptProperty]
	public string ClimbAnimation { get => _climbAnimation; set { _climbAnimation = value ?? string.Empty; OnPropertyChanged(); } }

	[ScriptProperty, SyncVar]
	public string CurrentCustomAnimation
	{
		get => _currentCustomAnimation;
		internal set
		{
			_currentCustomAnimation = value ?? string.Empty;
			PlayCurrentAnimation();
			OnPropertyChanged();
		}
	}

	[ScriptProperty, SyncVar]
	public bool AnimationOverride
	{
		get => _animationOverride;
		internal set
		{
			_animationOverride = value;
			OnPropertyChanged();
		}
	}

	public override void Ready()
	{
		base.Ready();
		if (_modelAsset?.Resource != null) OnModelLoaded(_modelAsset.Resource);
	}

	public override void Process(double delta)
	{
		base.Process(delta);
		if (AnimationOverride || CurrentState == _lastState) return;
		_lastState = CurrentState;
		string animation = CurrentState switch
		{
			CharacterModelStateEnum.Idle => IdleAnimation,
			CharacterModelStateEnum.Walking => WalkAnimation,
			CharacterModelStateEnum.Running => RunAnimation,
			CharacterModelStateEnum.Jumping => JumpAnimation,
			CharacterModelStateEnum.Climbing => ClimbAnimation,
			_ => IdleAnimation
		};
		PlayAnimationInternal(animation);
	}

	[ScriptMethod]
	public void PlayCustomAnimation(string animationName, bool overrideMovement = true)
	{
		if (Root?.Network?.IsServer != true) throw new InvalidOperationException("Custom character animations can only be changed by the server.");
		AnimationOverride = overrideMovement;
		PlayAnimationInternal(animationName);
	}

	[ScriptMethod]
	public void ResumeMovementAnimations()
	{
		if (Root?.Network?.IsServer != true) throw new InvalidOperationException("Custom character animations can only be changed by the server.");
		AnimationOverride = false;
		_lastState = (CharacterModelStateEnum)(-1);
		OnPropertyChanged(nameof(CurrentState));
	}

	private void PlayAnimationInternal(string animationName)
	{
		_currentCustomAnimation = animationName ?? string.Empty;
		PlayCurrentAnimation();
		OnPropertyChanged(nameof(CurrentCustomAnimation));
	}

	private void PlayCurrentAnimation()
	{
		if (_animationPlayer == null) return;
		if (string.IsNullOrWhiteSpace(_currentCustomAnimation))
		{
			_animationPlayer.Stop();
			return;
		}
		if (_animationPlayer.HasAnimation(_currentCustomAnimation))
		{
			_animationPlayer.Play(_currentCustomAnimation);
		}
	}

	private void OnModelLoaded(Resource resource)
	{
		if (resource is not PackedScene packedScene) return;
		_modelRoot?.QueueFree();
		_modelRoot = packedScene.Instantiate<Node3D>();
		GDNode3D.AddChild(_modelRoot);
		_animationPlayer = FindAnimationPlayer(_modelRoot);
		_attachments.Clear();
		PlayCurrentAnimation();
	}

	private static AnimationPlayer? FindAnimationPlayer(Node node)
	{
		if (node is AnimationPlayer player) return player;
		foreach (Node child in node.GetChildren())
		{
			AnimationPlayer? found = FindAnimationPlayer(child);
			if (found != null) return found;
		}
		return null;
	}

	public override Dynamic GetAttachment(CharacterAttachmentEnum attachmentEnum)
	{
		if (_attachments.TryGetValue(attachmentEnum, out Dynamic? existing) && !existing.IsDeleted) return existing;
		int index = (int)attachmentEnum;
		string markerName = index >= 0 && index < AttachmentNames.Length ? AttachmentNames[index] : "Attachment";
		Node3D marker = _modelRoot?.FindChild(markerName, true, false) as Node3D ?? new Node3D { Name = markerName };
		if (marker.GetParent() == null) (_modelRoot ?? GDNode3D).AddChild(marker);
		Dynamic attachment = New<Dynamic>();
		attachment.Name = markerName;
		attachment.OverrideGDNode(marker);
		_attachments[attachmentEnum] = attachment;
		return attachment;
	}
}
