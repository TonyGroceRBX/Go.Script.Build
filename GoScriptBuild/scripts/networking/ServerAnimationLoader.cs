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
	private Animator? _animator;

	public IReadOnlyDictionary<string, GsbAnimFile> Animations => _animations;

	public override void Init()
	{
		SetProcess(false);
		base.Init();
	}

	public override void Ready()
	{
		base.Ready();
		LoadAllAnimations();
		BindAnimator();
	}

	private void BindAnimator()
	{
		if (_animator != null) return;
		if (Root == null) return;
		foreach (Instance desc in Root.GetDescendants())
		{
			if (desc is Animator a)
			{
				_animator = a;
				break;
			}
		}
	}

	/// <summary>
	/// Scan and load all .gsbanim files from server_animations/ directory.
	/// Skips files larger than MaxFileSizeBytes or that fail to parse.
	/// </summary>
	public void LoadAllAnimations()
	{
		_animations.Clear();
		_animationRaw.Clear();

		string dirPath = ProjectSettings.GlobalizePath($"res://{AnimationsDir}");
		if (!Directory.Exists(dirPath))
		{
			GSB.Print($"[ServerAnimationLoader] Directory not found: {dirPath}");
			return;
		}

		foreach (string file in Directory.GetFiles(dirPath, $"*{AnimExt}"))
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
				if (anim == null || string.IsNullOrEmpty(anim.AnimationName))
				{
					GSB.PrintWarn($"[ServerAnimationLoader] Failed to parse {file}");
					continue;
				}

				_animations[anim.AnimationName] = anim;
				_animationRaw[anim.AnimationName] = System.Text.Encoding.UTF8.GetBytes(json);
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
		LoadAllAnimations();
		SyncToClients();
	}

	/// <summary>
	/// RPC: sync all animation data to clients. Called by server authority.
	/// Receives on client's ServerAnimationLoader and forwards to local Animator.
	/// </summary>
	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable)]
	private void NetSyncAnimations(byte[][] raws, string[] names)
	{
		if (_animator == null)
		{
			BindAnimator();
		}
		for (int i = 0; i < names.Length; i++)
		{
			try
			{
				GsbAnimFile? anim = JsonSerializer.Deserialize<GsbAnimFile>(System.Text.Encoding.UTF8.GetString(raws[i]));
				if (anim != null)
				{
					_animations[names[i]] = anim;
					_animationRaw[names[i]] = raws[i];
					_animator?.RegisterCustomAnimation(anim);
				}
			}
			catch (Exception ex)
			{
				GSB.PrintErr($"[ServerAnimationLoader] Failed to deserialize {names[i]}: {ex.Message}");
			}
		}
	}

	/// <summary>
	/// Send animation data to a specific client via the local Animator's RPC.
	/// </summary>
	public void SyncToClient(int peerId)
	{
		BindAnimator();
		if (_animator == null) return;

		List<string> names = [];
		List<byte[]> raws = [];
		foreach (var kv in _animations)
		{
			names.Add(kv.Key);
			raws.Add(_animationRaw[kv.Key]);
		}

		if (names.Count == 0) return;

		_animator.RpcId(peerId, nameof(Animator.NetRecvCustomAnimations), raws.ToArray(), names.ToArray());
	}

	/// <summary>
	/// Sync all animations to all connected clients via the local Animator's RPC.
	/// </summary>
	public void SyncToClients()
	{
		BindAnimator();
		if (_animator == null) return;

		List<string> names = [];
		List<byte[]> raws = [];
		foreach (var kv in _animations)
		{
			names.Add(kv.Key);
			raws.Add(_animationRaw[kv.Key]);
		}

		if (names.Count == 0) return;

		if (Root.Network.NetInstance == null) return;
		foreach (int peerId in Root.Network.NetInstance.PeerIds)
		{
			_animator.RpcId(peerId, nameof(Animator.NetRecvCustomAnimations), raws.ToArray(), names.ToArray());
		}
	}
}
