// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel;
using System.Text.Json;

namespace GoScriptBuild.Tests;

public class AnimationDataTest
{
	private static GsbAnimFile ValidClip() => new("Wave", 1, false,
		[new BoneTrack("Hand.R", [new BoneKeyframe(0, Quaternion.Identity), new BoneKeyframe(1, Quaternion.Identity)])]);

	[Fact]
	public void ValidRotationClipAndLegacyJsonAreAccepted()
	{
		Assert.True(ValidClip().TryValidate(["Hand.R"], out _));
		GsbAnimFile clip = JsonSerializer.Deserialize<GsbAnimFile>("""
			{"AnimationName":"Legacy","Duration":1,"Loop":true,"Tracks":[{"BoneName":"Hand.R","Keyframes":[{"Time":0,"RotationW":1}]}]}
			""")!;
		Assert.True(clip.TryValidate(["Hand.R"], out _));
		Assert.Empty(clip.Tracks[0].Positions);
		Assert.Empty(clip.Tracks[0].Scales);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(float.NaN)]
	[InlineData(float.PositiveInfinity)]
	[InlineData(float.NegativeInfinity)]
	[InlineData(3601)]
	public void InvalidDurationIsRejected(float duration)
	{
		GsbAnimFile clip = ValidClip();
		clip.Duration = duration;
		Assert.False(clip.TryValidate(null, out _));
	}

	[Fact]
	public void LegacyUnsortedUniqueKeyTimesRemainValid()
	{
		GsbAnimFile clip = ValidClip();
		clip.Tracks[0].Keyframes = [clip.Tracks[0].Keyframes[1], clip.Tracks[0].Keyframes[0]];
		Assert.True(clip.TryValidate(["Hand.R"], out _));
	}

	[Theory]
	[InlineData(-0.1f)]
	[InlineData(1.1f)]
	[InlineData(float.NaN)]
	[InlineData(float.PositiveInfinity)]
	[InlineData(float.NegativeInfinity)]
	[InlineData(0)]
	public void InvalidOrDuplicateKeyTimeIsRejected(float time)
	{
		GsbAnimFile clip = ValidClip();
		clip.Tracks[0].Keyframes[1].Time = time;
		Assert.False(clip.TryValidate(null, out _));
	}

	[Fact]
	public void UnknownDuplicateAndPathInjectionBonesAreRejected()
	{
		GsbAnimFile clip = ValidClip();
		Assert.False(clip.TryValidate(["Head"], out _));
		clip.Tracks = [clip.Tracks[0], clip.Tracks[0]];
		Assert.False(clip.TryValidate(null, out _));
		clip = ValidClip();
		clip.Tracks[0].BoneName = "../../Other:property";
		Assert.False(clip.TryValidate(null, out _));
	}

	[Fact]
	public void NullArraysEmptyTracksAndDegenerateQuaternionsAreRejected()
	{
		GsbAnimFile clip = ValidClip();
		clip.Tracks[0].Keyframes[0].RotationW = 0;
		Assert.False(clip.TryValidate(null, out _));
		clip = ValidClip();
		clip.Tracks[0].Keyframes = null!;
		Assert.False(clip.TryValidate(null, out _));
		clip.Tracks = [];
		Assert.False(clip.TryValidate(null, out _));
		clip.Tracks = [null!];
		Assert.False(clip.TryValidate(null, out _));
	}

	[Fact]
	public void PositionScaleChannelsRoundTripAndRejectNonfiniteValues()
	{
		GsbAnimFile clip = ValidClip();
		clip.Tracks[0].Positions = [new() { Time = 0, X = 2, Y = 3, Z = 4 }];
		clip.Tracks[0].Scales = [new() { Time = 0, X = 1, Y = 1, Z = 1 }];
		string json = JsonSerializer.Serialize(clip);
		GsbAnimFile restored = JsonSerializer.Deserialize<GsbAnimFile>(json)!;
		Assert.True(restored.TryValidate(["Hand.R"], out _));
		Assert.Equal(3, restored.Tracks[0].Positions[0].Y);
		restored.Tracks[0].Scales[0].X = float.NaN;
		Assert.False(restored.TryValidate(null, out _));
	}

	[Fact]
	public void EmptyNameAndOverlongNameAreRejected()
	{
		GsbAnimFile clip = ValidClip();
		foreach (string name in new[] { "", "   ", "Bad\nName", new string('a', 129) })
		{
			clip.AnimationName = name;
			Assert.False(clip.TryValidate(null, out _));
		}
	}
}
