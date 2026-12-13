// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using System;
using System.Collections.Generic;

namespace GoScriptBuild.Datamodel;

/// <summary>Applies a skeletal one-shot after locomotion, without a competing AnimationPlayer.</summary>
public partial class DirectAnimationOverlay : SkeletonModifier3D
{
	private Animation? _clip;
	private readonly List<(int Track, int Bone, Animation.TrackType Type)> _channels = [];
	private double _position;
	internal bool IsPlaying => _clip != null;

	internal void PlayClip(Animation clip)
	{
		Skeleton3D skeleton = GetSkeleton() ?? throw new InvalidOperationException("Overlay requires a skeleton parent.");
		_channels.Clear();
		for (int track = 0; track < clip.GetTrackCount(); track++)
		{
			// Match the legacy filter: constant/rest channels must not freeze locomotion.
			if (!clip.TrackIsEnabled(track) || clip.TrackGetKeyCount(track) < 2) continue;
			string[] path = clip.TrackGetPath(track).ToString().Split(':');
			int bone = path.Length == 2 ? skeleton.FindBone(path[1]) : -1;
			Animation.TrackType type = clip.TrackGetType(track);
			if (bone < 0 || (type != Animation.TrackType.Position3D && type != Animation.TrackType.Rotation3D && type != Animation.TrackType.Scale3D))
				throw new ArgumentException("One-shot contains an invalid skeletal track.");
			_channels.Add((track, bone, type));
		}
		_clip = clip;
		_position = 0;
		Influence = 0;
		Active = true;
	}

	internal void StopClip()
	{
		_clip = null;
		_channels.Clear();
		Influence = 0;
		Active = false;
	}

	public override void _ProcessModificationWithDelta(double delta)
	{
		if (_clip == null) return;
		Skeleton3D? skeleton = GetSkeleton();
		if (skeleton == null || _position >= _clip.Length) { StopClip(); return; }
		_position = Math.Min(_clip.Length, _position + Math.Max(0, delta));
		double fade = Math.Min(0.1, _clip.Length / 4);
		Influence = fade > 0 ? (float)Math.Clamp(Math.Min(_position / fade, (_clip.Length - _position) / fade), 0, 1) : 1;
		foreach (var (track, bone, type) in _channels)
		{
			// SkeletonModifier3D applies Influence itself and restores the base pose each frame.
			if (type == Animation.TrackType.Rotation3D) skeleton.SetBonePoseRotation(bone, _clip.RotationTrackInterpolate(track, _position));
			else if (type == Animation.TrackType.Position3D) skeleton.SetBonePosePosition(bone, _clip.PositionTrackInterpolate(track, _position));
			else skeleton.SetBonePoseScale(bone, _clip.ScaleTrackInterpolate(track, _position));
		}
		if (_position >= _clip.Length) StopClip();
	}
}
