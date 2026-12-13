// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using MemoryPack;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json;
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
	public BoneVectorKeyframe[] Positions { get; set; } = [];
	public BoneVectorKeyframe[] Scales { get; set; } = [];

	[MemoryPackConstructor, JsonConstructor]
	public BoneTrack() { }

	public BoneTrack(string boneName, BoneKeyframe[] keyframes)
	{
		BoneName = boneName;
		Keyframes = keyframes;
	}
}

[MemoryPackable]
public partial class BoneVectorKeyframe
{
	public float Time { get; set; }
	public float X { get; set; }
	public float Y { get; set; }
	public float Z { get; set; }

	public Vector3 ToVector3() => new(X, Y, Z);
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

	public bool TryValidate(IEnumerable<string>? boneNames, out string error)
	{
		error = "";
		HashSet<string>? bones = boneNames == null ? null : new(boneNames, StringComparer.Ordinal);
		if (string.IsNullOrWhiteSpace(AnimationName) || AnimationName.Length > 128 || AnimationName.Any(char.IsControl))
			error = "Animation name must contain 1-128 printable characters.";
		else if (!float.IsFinite(Duration) || Duration <= 0 || Duration > 3600)
			error = "Duration must be finite and between 0 and 3600 seconds.";
		else if (Tracks == null || Tracks.Length == 0 || Tracks.Length > 512)
			error = "Animation must contain 1-512 bone tracks.";
		if (error.Length != 0) return false;

		HashSet<string> seen = new(StringComparer.Ordinal);
		int keyCount = 0;
		foreach (BoneTrack track in Tracks!)
		{
			if (track == null || string.IsNullOrWhiteSpace(track.BoneName) || track.BoneName.Length > 128 ||
				track.BoneName.IndexOfAny([':', '/', '\\', '\0']) >= 0 || !seen.Add(track.BoneName) ||
				(bones != null && !bones.Contains(track.BoneName)))
			{
				error = "Track has an unknown, duplicate, or invalid bone name.";
				return false;
			}
			if (track.Keyframes == null || track.Positions == null || track.Scales == null ||
				track.Keyframes.Length + track.Positions.Length + track.Scales.Length == 0)
			{
				error = "Bone tracks must contain non-null keyframe arrays with at least one key.";
				return false;
			}
			HashSet<float> times = [];
			foreach (BoneKeyframe key in track.Keyframes)
			{
				if (key == null || !ValidTime(key.Time, times) ||
					!float.IsFinite(key.RotationX) || !float.IsFinite(key.RotationY) ||
					!float.IsFinite(key.RotationZ) || !float.IsFinite(key.RotationW) ||
					!float.IsFinite(key.ToQuaternion().LengthSquared()) || key.ToQuaternion().LengthSquared() < 0.000001f)
				{
					error = "Rotation keys require unique in-range times and finite nonzero quaternions.";
					return false;
				}
			}
			foreach (BoneVectorKeyframe[] keys in new[] { track.Positions, track.Scales })
			{
				times.Clear();
				foreach (BoneVectorKeyframe key in keys)
				{
					if (key == null || !ValidTime(key.Time, times) || !key.ToVector3().IsFinite())
					{
						error = "Vector keys require unique in-range times and finite components.";
						return false;
					}
				}
			}
			keyCount += track.Keyframes.Length + track.Positions.Length + track.Scales.Length;
			if (keyCount > 32768) { error = "Animation exceeds 32768 keys."; return false; }
		}
		return true;
	}

	private bool ValidTime(float time, HashSet<float> times) => float.IsFinite(time) && time >= 0 && time <= Duration && times.Add(time);

	internal static GsbAnimFile FromAnimation(string name, Animation animation, IEnumerable<string> boneNames)
	{
		if (animation.LoopMode == Animation.LoopModeEnum.Pingpong)
			throw new InvalidDataException("Ping-pong clips must be baked to linear keys before import.");
		HashSet<string> bones = new(boneNames, StringComparer.Ordinal);
		if (animation.GetTrackCount() > 1536) throw new InvalidDataException("Animation exceeds the skeletal track limit.");
		Dictionary<string, BoneTrack> tracks = new(StringComparer.Ordinal);
		HashSet<string> channels = new(StringComparer.Ordinal);
		int totalKeys = 0;
		for (int i = 0; i < animation.GetTrackCount(); i++)
		{
			Animation.TrackType type = animation.TrackGetType(i);
			if (type != Animation.TrackType.Rotation3D && type != Animation.TrackType.Position3D && type != Animation.TrackType.Scale3D)
				throw new InvalidDataException("Only skeletal rotation, position, and scale tracks are accepted; method/property/audio tracks are rejected.");
			string[] path = animation.TrackGetPath(i).ToString().Split(':');
			if (path.Length != 2 || !bones.Contains(path[1]))
				throw new InvalidDataException($"Track bone is missing from the rig: {animation.TrackGetPath(i)}. Retarget explicitly before importing.");
			if (!channels.Add(path[1] + ":" + type)) throw new InvalidDataException("Duplicate bone animation channel.");
			if (animation.TrackGetInterpolationType(i) != Animation.InterpolationType.Linear)
				throw new InvalidDataException("Only linear skeletal interpolation is supported. Bake the source clip before import.");
			if (!tracks.TryGetValue(path[1], out BoneTrack? bone)) tracks.Add(path[1], bone = new() { BoneName = path[1] });
			int count = animation.TrackGetKeyCount(i);
			totalKeys += count;
			if (totalKeys > 32768) throw new InvalidDataException("Animation exceeds 32768 keys.");
			if (type == Animation.TrackType.Rotation3D)
			{
				bone.Keyframes = new BoneKeyframe[count];
				for (int k = 0; k < count; k++) bone.Keyframes[k] = new((float)animation.TrackGetKeyTime(i, k), animation.TrackGetKeyValue(i, k).AsQuaternion());
			}
			else
			{
				BoneVectorKeyframe[] keys = new BoneVectorKeyframe[count];
				for (int k = 0; k < count; k++)
				{
					Vector3 value = animation.TrackGetKeyValue(i, k).AsVector3();
					keys[k] = new() { Time = (float)animation.TrackGetKeyTime(i, k), X = value.X, Y = value.Y, Z = value.Z };
				}
				if (type == Animation.TrackType.Scale3D) bone.Scales = keys;
				else bone.Positions = keys;
			}
		}
		GsbAnimFile clip = new(name, (float)animation.Length, animation.LoopMode == Animation.LoopModeEnum.Linear, [.. tracks.Values]);
		if (!clip.TryValidate(bones, out string error)) throw new InvalidDataException(error);
		if (JsonSerializer.SerializeToUtf8Bytes(clip).Length > MaxFileSizeBytes)
			throw new InvalidDataException("Normalized clip exceeds 256 KB. Reduce key density or split the clip.");
		return clip;
	}

	internal Animation CreateAnimation(string skeletonPath)
	{
		Animation animation = new()
		{
			Length = Duration,
			LoopMode = Loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None
		};
		foreach (BoneTrack bone in Tracks)
		{
			if (bone.Keyframes.Length != 0)
			{
				int track = animation.AddTrack(Animation.TrackType.Rotation3D);
				animation.TrackSetPath(track, $"{skeletonPath}:{bone.BoneName}");
				foreach (BoneKeyframe key in bone.Keyframes.OrderBy(key => key.Time))
					animation.RotationTrackInsertKey(track, key.Time, key.ToQuaternion().Normalized());
			}
			foreach (bool scale in new[] { false, true })
			{
				BoneVectorKeyframe[] keys = scale ? bone.Scales : bone.Positions;
				if (keys.Length == 0) continue;
				int track = animation.AddTrack(scale ? Animation.TrackType.Scale3D : Animation.TrackType.Position3D);
				animation.TrackSetPath(track, $"{skeletonPath}:{bone.BoneName}");
				foreach (BoneVectorKeyframe key in keys.OrderBy(key => key.Time))
				{
					if (scale) animation.ScaleTrackInsertKey(track, key.Time, key.ToVector3());
					else animation.PositionTrackInsertKey(track, key.Time, key.ToVector3());
				}
			}
		}
		return animation;
	}
}
