// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GoScriptBuild.Creator.UI;

/// <summary>Normalizes external clips into bounded, skeletal-only project data.</summary>
internal static class AnimationClipImporter
{
	internal const int MaxSourceBytes = 32 * 1024 * 1024;

	internal static GsbAnimFile[] Read(string path, string[] bones)
	{
		FileInfo info = new(path);
		string extension = info.Extension.ToLowerInvariant();
		if (!info.Exists || info.Length == 0 || info.Length > MaxSourceBytes)
			throw new InvalidDataException("Animation source must contain 1 byte to 32 MB.");
		if (extension == ".gsbanim")
		{
			if (info.Length > GsbAnimFile.MaxFileSizeBytes) throw new InvalidDataException(".gsbanim exceeds 256 KB.");
			GsbAnimFile clip = JsonSerializer.Deserialize<GsbAnimFile>(File.ReadAllBytes(path))
				?? throw new InvalidDataException("Animation JSON is empty.");
			Validate(clip, bones);
			return [clip];
		}
		if (extension == ".anim")
		{
			// Do not deserialize arbitrary Godot object graphs or scripts from third-party resources.
			string text = Encoding.UTF8.GetString(File.ReadAllBytes(path));
			if (!text.TrimStart().StartsWith("[gd_resource type=\"Animation\"", StringComparison.Ordinal) ||
				text.Contains("[ext_resource", StringComparison.OrdinalIgnoreCase) ||
				text.Contains("[sub_resource", StringComparison.OrdinalIgnoreCase) ||
				text.Contains("script", StringComparison.OrdinalIgnoreCase) ||
				Regex.IsMatch(text, @"\b(?:Object|(?:Ext|Sub)?Resource)\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
				throw new InvalidDataException("Only standalone text Animation .anim resources are safe to import. Export binary resources as glTF or .gsbanim first.");
			using Animation animation = ResourceLoader.Load<Animation>(path, "Animation", ResourceLoader.CacheMode.Ignore)
				?? throw new InvalidDataException("Godot could not read the Animation resource.");
			return [GsbAnimFile.FromAnimation(Path.GetFileNameWithoutExtension(path), animation, bones)];
		}
		if (extension != ".glb" && extension != ".gltf")
			throw new InvalidDataException("Supported formats: .gsbanim, .anim, .glb, .gltf.");

		byte[] buffer = File.ReadAllBytes(path);
		ValidateEmbeddedGltf(buffer, extension);
		using GltfDocument document = new();
		using GltfState state = new() { CreateAnimations = true };
		Error result = document.AppendFromBuffer(buffer, "", state);
		if (result != Error.Ok) throw new InvalidDataException($"Godot glTF import failed: {result}.");
		Node? scene = document.GenerateScene(state);
		if (scene == null) throw new InvalidDataException("glTF did not produce a scene.");
		try
		{
			List<GsbAnimFile> clips = [];
			foreach (AnimationPlayer player in FindPlayers(scene))
				foreach (string key in player.GetAnimationList())
				{
					if (key == "RESET") continue;
					clips.Add(GsbAnimFile.FromAnimation(key, player.GetAnimation(key), bones));
				}
			if (clips.Count == 0) throw new InvalidDataException("The source contains no skeletal animation clips.");
			if (clips.Select(c => c.AnimationName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != clips.Count)
				throw new InvalidDataException("The source contains duplicate clip names.");
			return [.. clips];
		}
		finally { scene.Free(); }
	}

	private static void ValidateEmbeddedGltf(byte[] bytes, string extension)
	{
		ReadOnlyMemory<byte> json = bytes;
		if (extension == ".glb")
		{
			if (bytes.Length < 20 || BitConverter.ToUInt32(bytes, 0) != 0x46546C67 ||
				BitConverter.ToUInt32(bytes, 4) != 2 || BitConverter.ToUInt32(bytes, 8) != bytes.Length ||
				BitConverter.ToUInt32(bytes, 16) != 0x4E4F534A)
				throw new InvalidDataException("Invalid glTF 2 binary header.");
			uint length = BitConverter.ToUInt32(bytes, 12);
			if (length > bytes.Length - 20) throw new InvalidDataException("Invalid glTF JSON chunk length.");
			json = bytes.AsMemory(20, (int)length);
		}
		using JsonDocument document = JsonDocument.Parse(json);
		CheckUris(document.RootElement);
	}

	private static void CheckUris(JsonElement element)
	{
		if (element.ValueKind == JsonValueKind.Object)
			foreach (JsonProperty property in element.EnumerateObject())
			{
				if (property.NameEquals("uri") && (property.Value.ValueKind != JsonValueKind.String ||
					!property.Value.GetString()!.StartsWith("data:", StringComparison.OrdinalIgnoreCase)))
					throw new InvalidDataException("External glTF dependencies are not imported. Export an embedded .glb/.gltf so the project remains portable and cannot read unrelated files.");
				CheckUris(property.Value);
			}
		else if (element.ValueKind == JsonValueKind.Array)
			foreach (JsonElement child in element.EnumerateArray()) CheckUris(child);
	}

	internal static IEnumerable<AnimationPlayer> FindPlayers(Node root)
	{
		if (root is AnimationPlayer player) yield return player;
		foreach (Node child in root.GetChildren())
			foreach (AnimationPlayer nested in FindPlayers(child)) yield return nested;
	}

	private static void Validate(GsbAnimFile clip, string[] bones)
	{
		if (!clip.TryValidate(bones, out string error)) throw new InvalidDataException(error);
		if (JsonSerializer.SerializeToUtf8Bytes(clip).Length > GsbAnimFile.MaxFileSizeBytes)
			throw new InvalidDataException("Normalized clip exceeds 256 KB. Reduce key density or split the clip.");
	}
}
