// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using MemoryPack;
using System.Text.Json.Serialization;

namespace GoScriptBuild.Datamodel;

/// <summary>
/// .gsbanim animation data format. Stores bone rotation keyframes for skeletal animation.
/// Max file size: 256 KB.
/// </summary>
[MemoryPackable]
public partial class AnimationData
{
	public string Name { get; set; } = "";
	public float Duration { get; set; } = 1f;
	public bool Loop { get; set; } = false;

	[MemoryPackConstructor, JsonConstructor]
	public AnimationData() { }

	public AnimationData(string name, float duration, bool loop)
	{
		Name = name;
		Duration = duration;
		Loop = loop;
	}
}

/// <summary>
/// A single keyframe for a bone track.
/// </summary>
[MemoryPackable]
public partial class BoneKeyframe
{
	public float Time { get; set; }
	public float RotationX { get; set; }
	public float RotationY { get; set; }
	public float RotationZ { get; set; }
	public float RotationW { get; set; }

	[MemoryPackConstructor, JsonConstructor]
	public BoneKeyframe() { }

	public BoneKeyframe(float time, Quaternion rotation)
	{
		Time = time;
		RotationX = rotation.X;
		RotationY = rotation.Y;
		RotationZ = rotation.Z;
		RotationW = rotation.W;
	}

	public Quaternion ToQuaternion() => new(RotationX, RotationY, RotationZ, RotationW);
}

/// <summary>
/// A bone animation track containing ordered keyframes.
/// </summary>
[MemoryPackable]
public partial class BoneTrack
{
	public string BoneName { get; set; } = "";
	public BoneKeyframe[] Keyframes { get; set; } = [];

	[MemoryPackConstructor, JsonConstructor]
	public BoneTrack() { }

	public BoneTrack(string boneName, BoneKeyframe[] keyframes)
	{
		BoneName = boneName;
		Keyframes = keyframes;
	}
}

/// <summary>
/// Complete .gsbanim animation container: name, duration, loop flag, and bone tracks.
/// </summary>
[MemoryPackable]
public partial class GsbAnimFile
{
	public string AnimationName { get; set; } = "";
	public float Duration { get; set; } = 1f;
	public bool Loop { get; set; } = false;
	public BoneTrack[] Tracks { get; set; } = [];

	[MemoryPackConstructor, JsonConstructor]
	public GsbAnimFile() { }

	public GsbAnimFile(string animationName, float duration, bool loop, BoneTrack[] tracks)
	{
		AnimationName = animationName;
		Duration = duration;
		Loop = loop;
		Tracks = tracks;
	}

	/// <summary>
	/// Maximum allowed .gsbanim file size in bytes (256 KB).
	/// </summary>
	public const int MaxFileSizeBytes = 256 * 1024;
}
