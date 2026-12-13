// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Networking;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace GoScriptBuild.Networking;

/// <summary>
/// Server-side animation loader. Scans server_animations/*.gsbanim (max 256 KB each),
/// parses them, and syncs animation data to clients via RPC.
/// </summary>
[Instantiable]
public partial class ServerAnimationLoader : Instance
{
	private const string AnimationsDir = "server_animations";
	private const string AnimExt = ".gsbanim";

	private readonly Dictionary<string, GsbAnimFile> _animations = [];
	private readonly Dictionary<string, byte[]> _animationRaw = [];
	private readonly ConditionalWeakTable<Animator, Dictionary<string, string>> _applied = new();
	private bool _watching;

	public IReadOnlyDictionary<string, GsbAnimFile> Animations => _animations;

	public override void Init()
	{
		SetProcess(false);
		base.Init();
	}

	public override void Ready()
	{
		base.Ready();
		Animator.AnimationReady += OnAnimatorReady;
		_watching = true;
		if (Root?.Network?.IsServer == true) Root.Network.PeerPreInit += OnPeerPreInit;
		if (CanLoadLocalFiles) { LoadAllAnimations(); BindAnimators(); }
	}

	public override void PreDelete()
	{
		if (_watching) Animator.AnimationReady -= OnAnimatorReady;
		if (Root?.Network != null) Root.Network.PeerPreInit -= OnPeerPreInit;
		_watching = false;
		base.PreDelete();
	}

	private bool CanLoadLocalFiles => Root?.Network?.IsServer == true || Root?.SessionType == World.SessionTypeEnum.Creator;

	private void OnPeerPreInit(int peerId)
	{
		// Runs before the initial property snapshot: every rig carries its own portable data.
		BindAnimators();
	}

	private void OnAnimatorReady(Animator animator)
	{
		if (animator.Root == Root && Root != null) ApplyToAnimator(animator);
	}

	internal void BindAnimators()
	{
		if (Root == null) return;
		foreach (Animator animator in Root.GetDescendants().OfType<Animator>()) ApplyToAnimator(animator);
	}

	internal void ApplyToAnimator(Animator animator)
	{
		Dictionary<string, string> previous = _applied.GetOrCreateValue(animator);
		Dictionary<string, GsbAnimFile> merged = new(animator.CustomAnimations, StringComparer.OrdinalIgnoreCase);
		foreach (var (name, json) in previous)
		{
			// Do not erase an embedded clip that the creator replaced since the last reload.
			if (merged.TryGetValue(name, out GsbAnimFile? clip) && JsonSerializer.Serialize(clip) == json) merged.Remove(name);
		}
		Dictionary<string, string> applied = new(StringComparer.OrdinalIgnoreCase);
		foreach (GsbAnimFile clip in _animations.Values)
		{
			if (merged.ContainsKey(clip.AnimationName) || !animator.SupportsCustomAnimation(clip)) continue;
			merged.Add(clip.AnimationName, clip);
			applied.Add(clip.AnimationName, JsonSerializer.Serialize(clip));
		}
		string data = JsonSerializer.Serialize(merged.Values.OrderBy(clip => clip.AnimationName, StringComparer.Ordinal).ToArray());
		try
		{
			if (animator.CustomAnimationData != data) animator.CustomAnimationData = data;
			previous.Clear();
			foreach (var pair in applied) previous.Add(pair.Key, pair.Value);
		}
		catch (Exception exception) { GSB.PrintWarn($"[ServerAnimationLoader] Rig {animator.Name} rejected clips: {exception.Message}"); }
	}

	/// <summary>
	/// Scan and load all .gsbanim files from server_animations/ directory.
	/// Skips files larger than MaxFileSizeBytes or that fail to parse.
	/// </summary>
	public void LoadAllAnimations()
	{
		if (!CanLoadLocalFiles) return;
		LoadAnimationsFromDirectory(ProjectSettings.GlobalizePath($"res://{AnimationsDir}"));
	}

	internal void LoadAnimationsFromDirectory(string dirPath)
	{
		_animations.Clear();
		_animationRaw.Clear();

		if (!Directory.Exists(dirPath))
		{
			GSB.Print($"[ServerAnimationLoader] Directory not found: {dirPath}");
			return;
		}

		int totalBytes = 2;
		HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
		foreach (string file in Directory.GetFiles(dirPath, $"*{AnimExt}").OrderBy(file => file, StringComparer.Ordinal))
		{
			try
			{
				FileInfo info = new(file);
				if (info.Length > GsbAnimFile.MaxFileSizeBytes)
				{
					GSB.PrintWarn($"[ServerAnimationLoader] Skipping {file}: size {info.Length} exceeds {GsbAnimFile.MaxFileSizeBytes} bytes");
					continue;
				}

				string json = File.ReadAllText(file);
				GsbAnimFile? anim = JsonSerializer.Deserialize<GsbAnimFile>(json);
				if (anim == null || !anim.TryValidate(null, out _))
				{
					GSB.PrintWarn($"[ServerAnimationLoader] Failed to parse {file}");
					continue;
				}

				byte[] canonical = JsonSerializer.SerializeToUtf8Bytes(anim);
				if (canonical.Length > GsbAnimFile.MaxFileSizeBytes || _animations.Count >= 64 || totalBytes + canonical.Length + 1 > 2 * 1024 * 1024 || !names.Add(anim.AnimationName))
					throw new InvalidDataException("Duplicate clip name or animation count/size limit exceeded.");
				_animations.Add(anim.AnimationName, anim);
				_animationRaw.Add(anim.AnimationName, canonical);
				totalBytes += canonical.Length + 1;
				GSB.Print($"[ServerAnimationLoader] Loaded animation: {anim.AnimationName} ({info.Length} bytes)");
			}
			catch (Exception ex)
			{
				GSB.PrintErr($"[ServerAnimationLoader] Error loading {file}: {ex.Message}");
			}
		}

		GSB.Print($"[ServerAnimationLoader] Loaded {_animations.Count} animations");
	}

	/// <summary>
	/// Get animation data by name. Returns null if not found.
	/// </summary>
	public GsbAnimFile? GetAnimation(string name)
	{
		return _animations.TryGetValue(name, out GsbAnimFile? anim) ? anim : null;
	}

	/// <summary>
	/// Get raw JSON bytes for an animation by name.
	/// </summary>
	public byte[]? GetAnimationRaw(string name)
	{
		return _animationRaw.TryGetValue(name, out byte[]? raw) ? raw : null;
	}

	/// <summary>
	/// Returns all loaded animation names.
	/// </summary>
	public string[] GetAnimationNames()
	{
		return [.. _animations.Keys];
	}

	/// <summary>
	/// Reload all animations from disk. Call after adding new .gsbanim files.
	/// </summary>
	[ScriptMethod]
	public void ReloadAnimations()
	{
		if (!CanLoadLocalFiles) throw new InvalidOperationException("Only the server or offline Creator can reload animation files.");
		LoadAllAnimations();
		BindAnimators();
		SyncToClients();
	}

	/// <summary>
	/// RPC: sync all animation data to clients. Called by server authority.
	/// Receives on the matching loader and applies to every current and future rig in its world.
	/// </summary>
	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable)]
	private void NetSyncAnimations(byte[][] raws, string[] names)
	{
		if (raws.Length != names.Length || names.Length > 64 || raws.Sum(raw => (long)(raw?.Length ?? 0)) > 2 * 1024 * 1024) return;
		Dictionary<string, GsbAnimFile> clips = new(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < names.Length; i++)
		{
			try
			{
				if (raws[i].Length > GsbAnimFile.MaxFileSizeBytes) return;
				GsbAnimFile? anim = JsonSerializer.Deserialize<GsbAnimFile>(raws[i]);
				if (anim == null || anim.AnimationName != names[i] || !anim.TryValidate(null, out _) || !clips.TryAdd(anim.AnimationName, anim)) return;
			}
			catch (Exception ex)
			{
				GSB.PrintErr($"[ServerAnimationLoader] Failed to deserialize {names[i]}: {ex.Message}");
				return;
			}
		}
		_animations.Clear();
		_animationRaw.Clear();
		foreach (var (name, clip) in clips)
		{
			_animations.Add(name, clip);
			_animationRaw.Add(name, JsonSerializer.SerializeToUtf8Bytes(clip));
		}
		BindAnimators();
	}

	/// <summary>
	/// Explicit resync; initial joins already receive each Animator's embedded data.
	/// </summary>
	public void SyncToClient(int peerId)
	{
		if (Root?.Network?.IsServer != true) return;
		BindAnimators();
		string[] names = _animations.Keys.OrderBy(name => name, StringComparer.Ordinal).ToArray();
		RpcId(peerId, nameof(NetSyncAnimations), names.Select(name => _animationRaw[name]).ToArray(), names);
	}

	/// <summary>
	/// Sync all animations to connected clients without selecting a privileged first rig.
	/// </summary>
	public void SyncToClients()
	{
		if (Root?.Network?.IsServer != true || Root.Network.NetInstance == null) return;
		foreach (int peerId in Root.Network.NetInstance.PeerIds) SyncToClient(peerId);
	}
}
