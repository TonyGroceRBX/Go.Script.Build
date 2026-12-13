// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Creator.UI;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Datamodel.Resources;
using GoScriptBuild.Formats;
using GoScriptBuild.Networking;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace GoScriptBuild.Creator;

/// <summary>Explicit local-only verification entry. Never creates a NetworkService or opens a server.</summary>
public partial class AnimationVerification : Node
{
	private static void Check(bool condition, string message)
	{
		if (!condition) throw new InvalidOperationException(message);
	}

	private static void Rejected(Action action, string message)
	{
		try { action(); }
		catch (Exception exception) when (exception is InvalidDataException || exception is JsonException || exception is ArgumentException) { return; }
		throw new InvalidOperationException(message);
	}

	public override async void _Ready()
	{
		string directory = Path.Combine("/tmp/kilo", "gsb-phase4-" + Guid.NewGuid().ToString("N"));
		ServerAnimationLoader? loader = null;
		try
		{
			Directory.CreateDirectory(directory);
			Node3D rig = GD.Load<PackedScene>("res://assets/goscriptbuild/avatar/gsb_rigged_avatar.glb").Instantiate<Node3D>();
			AddChild(rig);
			AnimationPlayer[] players = [.. AnimationClipImporter.FindPlayers(rig)];
			Check(players.Length != 0, "Bundled rig has no AnimationPlayer.");
			string[] allRigKeys = players.SelectMany(player => player.GetAnimationList()).Distinct(StringComparer.Ordinal).OrderBy(key => key, StringComparer.Ordinal).ToArray();
			foreach (AnimationPlayer player in players)
			{
				player.Stop();
				string[] actual = player.GetAnimationList().OrderBy(key => key, StringComparer.OrdinalIgnoreCase).ThenBy(key => key, StringComparer.Ordinal).ToArray();
				Check(actual.SequenceEqual(AnimationBrowserDock.FilterClips(player, "")), "Empty browser query omits or changes actual animation keys.");
				GD.Print($"PHASE4_PLAYER {rig.GetPathTo(player)} CLIPS={actual.Length}");
				foreach (string key in actual) GD.Print("PHASE4_CLIP ", rig.GetPathTo(player), "::", key);
			}
			AnimationPlayer first = players[0];
			Skeleton3D skeleton = AnimationBrowserDock.FindSkeleton(rig) ?? throw new InvalidOperationException("Rig has no skeleton.");
			string[] bones = Enumerable.Range(0, skeleton.GetBoneCount()).Select(index => skeleton.GetBoneName(index).ToString()).ToArray();
			Check(bones.Length != 0, "Rig has no bones.");
			string skeletonPath = first.GetNode(first.RootNode).GetPathTo(skeleton).ToString();
			GsbAnimFile fixture = new("LocalFixture", 1, false,
				[new BoneTrack(bones[0], [new BoneKeyframe(0, Quaternion.Identity), new BoneKeyframe(1, Quaternion.FromEuler(new Vector3(0, 0.3f, 0)))])]);
			string valid = Path.Combine(directory, "valid.gsbanim");
			File.WriteAllText(valid, JsonSerializer.Serialize(fixture));
			Check(AnimationClipImporter.Read(valid, bones).Single().AnimationName == fixture.AnimationName, "Valid JSON import failed.");
			string malformed = Path.Combine(directory, "malformed.gsbanim");
			File.WriteAllText(malformed, "{");
			Rejected(() => AnimationClipImporter.Read(malformed, bones), "Malformed JSON was accepted.");
			GsbAnimFile missing = new("MissingBone", 1, false, [new BoneTrack("__unknown_bone__", [new BoneKeyframe(0, Quaternion.Identity)])]);
			File.WriteAllText(malformed, JsonSerializer.Serialize(missing));
			Rejected(() => AnimationClipImporter.Read(malformed, bones), "Unknown bone was accepted.");
			string external = Path.Combine(directory, "external.gltf");
			File.WriteAllText(external, "{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"uri\":\"../../unrelated.bin\",\"byteLength\":4}]}");
			Rejected(() => AnimationClipImporter.Read(external, bones), "External glTF dependency was accepted.");

			string text = Path.Combine(directory, "fixture.tres");
			using (Animation animation = fixture.CreateAnimation(skeletonPath))
				Check(ResourceSaver.Save(animation, text) == Error.Ok, "Could not write standalone text Animation fixture.");
			string anim = Path.Combine(directory, "fixture.anim");
			File.Move(text, anim);
			Check(AnimationClipImporter.Read(anim, bones).Length == 1, "Safe text .anim import failed.");
			string gltf = Path.Combine(directory, "fixture.gltf");
			File.WriteAllText(gltf, EmbeddedGltf(bones[0]));
			Check(AnimationClipImporter.Read(gltf, bones).Length == 1, "Embedded glTF animation import failed.");
			using (GltfDocument document = new())
			using (GltfState state = new())
			{
				Check(document.AppendFromBuffer(File.ReadAllBytes(gltf), "", state) == Error.Ok, "Godot fixture glTF parse failed.");
				string glb = Path.Combine(directory, "fixture.glb");
				Check(document.WriteToFilesystem(state, glb) == Error.Ok, "Godot fixture GLB export failed.");
				Check(AnimationClipImporter.Read(glb, bones).Length == 1, "Embedded GLB animation import failed.");
			}
			GD.Print("PHASE4_IMPORTS_OK gsbanim anim gltf glb; malformed/missing-bone/external-uri rejected");

			World world = new(); // No InitEntry/Setup/NetworkService: no listeners, peers, account, or HTTP initialization.
			world.Root = world;
			Animator owner = new() { Root = world, AutoInit = false };
			owner.BindDirectAnimationPlayer(first);
			owner.StoreCustomAnimations([fixture]);
			string saved = Path.Combine(directory, "stored-model.json");
			File.WriteAllText(saved, GoScriptBuildFormat.SaveModelAsJSON(owner));
			File.Delete(valid);
			Animator reopened = (Animator)(GoScriptBuildFormat.LoadModel(world, File.ReadAllBytes(saved)) ?? throw new InvalidOperationException("Stored Animator model did not reopen."));
			Check(reopened.CustomAnimations.ContainsKey(fixture.AnimationName), "Real model serialization omitted embedded animation data.");
			Check(reopened.CustomAnimationData == owner.CustomAnimationData, "Embedded clip data changed after source-free reopen.");
			GD.Print("PHASE4_REOPEN_OK actual PolyFormat model, original .gsbanim deleted");

			// A source directory fixture reaches both existing targets and a later direct-rig bind.
			File.WriteAllText(valid, JsonSerializer.Serialize(fixture));
			loader = new ServerAnimationLoader { Root = world };
			loader.LoadAnimationsFromDirectory(directory);
			loader.Ready();
			Animator npc = new() { Root = world, AutoInit = false };
			Animator playerRig = new() { Root = world, AutoInit = false };
			loader.ApplyToAnimator(npc);
			loader.ApplyToAnimator(playerRig);
			Check(npc.CustomAnimations.ContainsKey(fixture.AnimationName) && playerRig.CustomAnimations.ContainsKey(fixture.AnimationName), "Loader skipped one of the current Animators.");
			Animator lateRig = new() { Root = world, AutoInit = false };
			lateRig.BindDirectAnimationPlayer(first); // Raises the same ready notification used by late NPC/player rigs.
			Check(lateRig.CustomAnimations.ContainsKey(fixture.AnimationName), "Loader skipped a late-added rig.");
			GD.Print("PHASE4_LOADER_OK multiple targets and late-ready rig");

			AnimationLibrary meshLibrary = new();
			meshLibrary.AddAnimation("clip", fixture.CreateAnimation("legacy/wrong/path"));
			lateRig.ApplyMeshAnimationLibrary("LocalMesh", "local_mesh", meshLibrary, MeshAnimationAsset.MeshAnimationTypeEnum.OneShot);
			Check(lateRig.TryPlayDirectOneShot("LocalMesh/clip"), "Mesh one-shot was not routed to the actual GLB rig.");
			DirectAnimationOverlay overlay = skeleton.GetChildren().OfType<DirectAnimationOverlay>().Last();
			overlay._ProcessModificationWithDelta(0.25);
			Check(overlay.IsPlaying && overlay.Influence > 0, "Direct skeletal overlay did not advance.");
			overlay._ProcessModificationWithDelta(1);
			Check(!overlay.IsPlaying, "Direct skeletal overlay did not finish.");
			GD.Print("PHASE4_DIRECT_OVERLAY_OK remapped mesh asset; no legacy tree initialized");

			first.Stop();
			skeleton.ResetBonePoses();
			Quaternion before = skeleton.GetBonePoseRotation(0);
			AnimationBrowserDock browser = new();
			AddChild(browser);
			AnimationPlayer preview = browser.PreviewPlayer ?? throw new InvalidOperationException("Browser did not create its preview.");
			Check(preview.GetViewport() is SubViewport viewport && viewport.OwnWorld3D, "Browser preview shares the main world.");
			Check(allRigKeys.SequenceEqual(browser.VisibleClipKeys.OrderBy(key => key, StringComparer.Ordinal)), "Actual browser list does not match all loaded rig animations.");
			string[] playable = browser.VisibleClipKeys.Where(key => key != "RESET").Take(2).ToArray();
			Check(playable.Length == 2, "Rig needs two clips for preview transport validation.");
			foreach (string key in playable)
			{
				browser.Preview(key);
				preview.Advance(0.1);
				Check(preview.CurrentAnimation == key, "Preview selected a different clip.");
				preview.Pause();
				preview.Seek(0, true);
				preview.Play(key);
				preview.Stop();
			}
			Check(!first.IsPlaying() && skeleton.GetBonePoseRotation(0).IsEqualApprox(before), "Preview mutated an unrelated rig.");
			browser.QueueFree();
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			Check(!GodotObject.IsInstanceValid(preview), "Preview player survived dock disposal.");
			GD.Print("PHASE4_PREVIEW_OK two clips, transport, isolation, teardown");
			GD.Print("PHASE4_LOCAL_PASS");
			GetTree().Quit(0);
		}
		catch (Exception exception)
		{
			GD.PushError("PHASE4_LOCAL_FAIL " + exception);
			GetTree().Quit(1);
		}
		finally
		{
			loader?.PreDelete();
			if (Directory.Exists(directory)) Directory.Delete(directory, true);
		}
	}

	private static string EmbeddedGltf(string bone)
	{
		using MemoryStream stream = new();
		using BinaryWriter writer = new(stream);
		foreach (float value in new float[] { 0, 1, 0, 0, 0, 1, 0, 0.14943813f, 0, 0.9887711f, -0.1f, 0, 0, 0.1f, 0, 0, 0, 0.1f, 0 }) writer.Write(value);
		for (int i = 0; i < 12; i++) writer.Write((ushort)0);
		for (int i = 0; i < 12; i++) writer.Write(i % 4 == 0 ? 1f : 0f);
		string data = Convert.ToBase64String(stream.ToArray());
		return $$$"""
		{"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],
		"nodes":[{"name":"Rig","children":[1,2]},{"name":{{{JsonSerializer.Serialize(bone)}}}},{"name":"Mesh","mesh":0,"skin":0}],
		"skins":[{"joints":[1],"skeleton":0}],"meshes":[{"primitives":[{"attributes":{"POSITION":2,"JOINTS_0":3,"WEIGHTS_0":4}}]}],
		"buffers":[{"byteLength":148,"uri":"data:application/octet-stream;base64,{{{data}}}"}],
		"bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":8},{"buffer":0,"byteOffset":8,"byteLength":32},{"buffer":0,"byteOffset":40,"byteLength":36},{"buffer":0,"byteOffset":76,"byteLength":24},{"buffer":0,"byteOffset":100,"byteLength":48}],
		"accessors":[{"bufferView":0,"componentType":5126,"count":2,"type":"SCALAR","min":[0],"max":[1]},{"bufferView":1,"componentType":5126,"count":2,"type":"VEC4"},{"bufferView":2,"componentType":5126,"count":3,"type":"VEC3","min":[-0.1,0,0],"max":[0.1,0.1,0]},{"bufferView":3,"componentType":5123,"count":3,"type":"VEC4"},{"bufferView":4,"componentType":5126,"count":3,"type":"VEC4"}],
		"animations":[{"name":"LocalGltf","samplers":[{"input":0,"output":1,"interpolation":"LINEAR"}],"channels":[{"sampler":0,"target":{"node":1,"path":"rotation"}}]}]}
		""";
	}
}
