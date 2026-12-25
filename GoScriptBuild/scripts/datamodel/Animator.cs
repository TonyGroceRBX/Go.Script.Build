// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using MemoryPack;
using GoScriptBuild.Attributes;
using GoScriptBuild.Datamodel.Resources;
using GoScriptBuild.Networking;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace GoScriptBuild.Datamodel;

[Instantiable]
public partial class Animator : Instance
{
	public AnimationTree AnimationTree = null!;
	internal AnimationPlayer AnimPlay => AnimationTree.GetNode<AnimationPlayer>(AnimationTree.AnimPlayer);

	private AnimationNodeBlendTree _blendTreeRoot = null!;
	private AnimationNodeBlendTree _blendTree = null!;
	private AnimationNodeBlend2? _dynBlend = null!;
	private AnimationNodeStateMachine _dynTrack = null!;
	private AnimationNodeStateMachinePlayback _dynPlayback = null!;
	private static readonly StringName DynBlendPath = "parameters/DynBlend/blend_amount";
	private static readonly Dictionary<string, StringName> _oneShotActiveParams = [];
	private float _targetDynBlendValue = 0f;
	public HashSet<string> AnimationList = [];
	public Dictionary<string, MeshAnimationAsset> AnimationAssetList = [];

	private string _lastNodeName = null!;
	private string _lastNodeNameInDynState = null!;
	private bool _hasDynBlend = false;

	private string? _currentOneShot;
	private string? _pendingOneShot;

	private string _currentAnimation = "";
	private bool _queuePostAnimationImport = false;
	private readonly HashSet<string> _impluseOneShots = [];
	private int _customAnimCounter = 0;

	public Dictionary<string, GsbAnimFile> CustomAnimations = [];
	private bool _animationInitialized;
	private AnimationPlayer? _directPlayer;
	private bool _directAnimationActive;
	internal bool IsDirectAnimationPlaying => _directAnimationActive;
	internal bool IsOverlayPlaying => GodotObject.IsInstanceValid(_directOverlay) && _directOverlay!.IsPlaying;
	private string _customAnimationData = "[]";
	private readonly HashSet<string> _embeddedAnimationNames = new(StringComparer.Ordinal);
	internal static event Action<Animator>? AnimationReady;
	private readonly Dictionary<string, string> _directAnimationKeys = new(StringComparer.Ordinal);
	private readonly Dictionary<string, string> _directOneShotKeys = new(StringComparer.Ordinal);
	private DirectAnimationOverlay? _directOverlay;
	private string? _pendingDirectOneShot;
	private readonly Dictionary<string, (string LibraryKey, AnimationLibrary Library, MeshAnimationAsset.MeshAnimationTypeEnum Type)> _meshLibraries = [];
	private readonly List<(MeshAnimationAsset Asset, Action<Resource> Handler)> _meshHandlers = [];
	private string _meshAnimationBindings = "{}";
	private Dictionary<string, string> _meshAssetIDs = [];
	private readonly HashSet<string> _resolvingMeshAssets = [];

	// Network IDs are transient; portable authored clips use CustomAnimationData instead.
	[SyncVar]
	public string MeshAnimationBindings
	{
		get => _meshAnimationBindings;
		set
		{
			if (Encoding.UTF8.GetByteCount(value) > 32768) throw new ArgumentException("Animation bindings exceed 32 KB.");
			Dictionary<string, string> bindings = JsonSerializer.Deserialize<Dictionary<string, string>>(value)
				?? throw new ArgumentException("Animation bindings must be an object.");
			if (bindings.Count > 64 || bindings.Any(pair => string.IsNullOrWhiteSpace(pair.Key) || pair.Key.Length > 128 ||
				pair.Key.Any(char.IsControl) || string.IsNullOrWhiteSpace(pair.Value) || pair.Value.Length > 128))
				throw new ArgumentException("Invalid animation binding key or asset ID.");
			_meshAssetIDs = bindings;
			_meshAnimationBindings = value;
			ResolveMeshAnimationBindings();
			OnPropertyChanged();
		}
	}

	private void ResolveMeshAnimationBindings()
	{
		if (!_animationInitialized || Root == null) return;
		foreach (var (key, id) in _meshAssetIDs)
			if (!AnimationAssetList.ContainsKey(key) && _resolvingMeshAssets.Add(key)) _ = ResolveMeshAnimationBinding(key, id);
	}

	private async Task ResolveMeshAnimationBinding(string key, string id)
	{
		World world = Root;
		try
		{
			NetworkedObject? value = await world.WaitForNetObjectAsync(id);
			if (Root == world && _animationInitialized && value is MeshAnimationAsset asset &&
				_meshAssetIDs.GetValueOrDefault(key) == id && !AnimationAssetList.ContainsKey(key)) InternalImportMeshAnimation(key, asset);
		}
		catch (Exception exception) { GSB.PrintWarn($"[Animator] Animation binding failed: {exception.Message}"); }
		finally { _resolvingMeshAssets.Remove(key); }
	}

	// Embedded skeletal data travels with the world, clones, and initial authoritative state.
	[SaveInclude, CloneInclude, SyncVar]
	public string CustomAnimationData
	{
		get => _customAnimationData;
		set
		{
			if (Encoding.UTF8.GetByteCount(value) > 2 * 1024 * 1024)
				throw new ArgumentException("Embedded animation data exceeds 2 MB.");
			GsbAnimFile[] clips = JsonSerializer.Deserialize<GsbAnimFile[]>(value)
				?? throw new ArgumentException("Embedded animations must be an array.");
			if (clips.Length > 64) throw new ArgumentException("At most 64 custom clips are supported.");
			HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
			foreach (GsbAnimFile clip in clips)
			{
				if (clip == null) throw new ArgumentException("Null animation clip.");
				if (!clip.TryValidate(null, out string error)) throw new ArgumentException(error);
				if (!names.Add(clip.AnimationName)) throw new ArgumentException("Duplicate animation name.");
				if (JsonSerializer.SerializeToUtf8Bytes(clip).Length > GsbAnimFile.MaxFileSizeBytes)
					throw new ArgumentException("A custom clip exceeds 256 KB.");
			}
			foreach (string oldName in _embeddedAnimationNames)
			{
				if (clips.Any(clip => clip.AnimationName == oldName)) continue;
				CustomAnimations.Remove(oldName);
				AnimationList.Remove(oldName);
				if (!_animationInitialized) continue;
				if (_currentAnimation == oldName) InternalStopAnimation();
				string key = CustomKey(oldName);
				AnimationPlayer player = _directPlayer ?? AnimPlay;
				if (player.HasAnimationLibrary("custom_lib_" + key)) player.RemoveAnimationLibrary("custom_lib_" + key);
				if (_directPlayer == null)
				{
					if (AnimationTree.HasAnimationLibrary("custom_lib_" + key)) AnimationTree.RemoveAnimationLibrary("custom_lib_" + key);
					if (_dynTrack.HasNode(key)) _dynTrack.RemoveNode(key);
				}
			}
			_embeddedAnimationNames.Clear();
			_customAnimationData = value;
			foreach (GsbAnimFile clip in clips)
			{
				_embeddedAnimationNames.Add(clip.AnimationName);
				CustomAnimations[clip.AnimationName] = clip;
				if (_animationInitialized) ImportCustomAnimation(clip);
			}
			if (_animationInitialized && _currentAnimation.Length != 0) InternalPlayAnimation(_currentAnimation);
			OnPropertyChanged();
		}
	}

	internal void StoreCustomAnimations(GsbAnimFile[] clips)
	{
		Dictionary<string, GsbAnimFile> merged = new(CustomAnimations, StringComparer.OrdinalIgnoreCase);
		foreach (GsbAnimFile clip in clips)
		{
			if (_animationInitialized && FindAnimationSkeleton((_directPlayer ?? AnimPlay).GetNode((_directPlayer ?? AnimPlay).RootNode), clip.Tracks.Select(track => track.BoneName).ToArray()) == null)
				throw new ArgumentException($"Clip {clip.AnimationName} does not match the selected Animator's skeleton.");
			merged[clip.AnimationName] = clip;
		}
		CustomAnimationData = JsonSerializer.Serialize(merged.Values.ToArray());
	}

	public float BlendSpeed = 10f;

	[SyncVar]
	public bool AutoInit { get; set; } = true;

	[ScriptProperty, SyncVar]
	public string CurrentAnimation
	{
		get => _currentAnimation;
		set
		{
			string oldA = _currentAnimation;
			_currentAnimation = value;

			if (oldA != _currentAnimation)
			{
				if (_currentAnimation == "")
				{
					// Stop animation if is empty
					InternalStopAnimation();
				}
				else
				{
					// Play new animation
					InternalPlayAnimation(_currentAnimation);
				}
			}
			OnPropertyChanged();
		}
	}

	public override Node CreateGDNode()
	{
		return Globals.LoadNetworkedObjectScene(ClassName)!;
	}

	public override void Init()
	{
		// if (HasAuthority)
		// {
		// 	Root?.Network?.PeerPreInit += OnPeerPreInit;
		// }

		SetProcess(true);
		base.Init();
	}

	public override void Ready()
	{
		base.Ready();
		if (AutoInit)
		{
			AnimatorInit();
		}
		if (_queuePostAnimationImport)
		{
			PostAnimationImport();
		}
	}

	// private void OnPeerPreInit(int peerID)
	// {
	// 	List<AnimationKeyVal> idPair = [];
	// 	foreach (var (animKey, asset) in AnimationAssetList)
	// 	{
	// 		idPair.Add(new() { Key = animKey, ID = asset.NetworkedObjectID });
	// 	}
	// 	RpcId(peerID, nameof(NetRecvAnimationAssets), SerializeUtils.Serialize<AnimationKeyVal[]>([.. idPair]));
	// }

	public override void PreDelete()
	{
		foreach (var (asset, handler) in _meshHandlers) asset.ResourceLoaded -= handler;
		_meshHandlers.Clear();
		if (GodotObject.IsInstanceValid(_directOverlay)) _directOverlay!.QueueFree();
		_directOverlay = null;
		_animationInitialized = false;
		_directAnimationActive = false;
		_directPlayer = null;
		// if (HasAuthority)
		// {
		// 	Root?.Network?.PeerPreInit -= OnPeerPreInit;
		// }

		AnimationList.Clear();
		base.PreDelete();
	}

	public override void EnterTree()
	{
		base.EnterTree();
		if (!_animationInitialized) return;
		AnimationReady?.Invoke(this);
		PlayStartAnimation();
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable)]
	private void NetRecvAnimationAssets(byte[] raw)
	{
		AnimationKeyVal[] idPair = SerializeUtils.Deserialize<AnimationKeyVal[]>(raw) ?? [];
		foreach (var kv in idPair)
		{
			NetImportAnimAsset(kv.Key, kv.ID);
		}
	}

	internal void AnimatorInit()
	{
		if ((Parent as GoScriptBuildModel)?.AnimPlayer is AnimationPlayer directPlayer)
		{
			BindDirectAnimationPlayer(directPlayer);
			return;
		}
		AnimationTree ??= GDNode.GetNode<AnimationTree>("AnimationTree");
		// Get the TreeRoot
		if (AnimationTree.TreeRoot is not AnimationNodeBlendTree tree)
		{
			tree = new AnimationNodeBlendTree();
			AnimationTree.TreeRoot = tree;
		}

		_blendTreeRoot = tree;

		if (_blendTreeRoot.HasNode("DynBlend"))
		{
			_hasDynBlend = true;
			_dynBlend = (AnimationNodeBlend2)_blendTreeRoot.GetNode("DynBlend");
		}

		if (!_blendTreeRoot.HasNode("DynBlendTree"))
		{
			_blendTree = new();
			_blendTreeRoot.AddNode("DynBlendTree", _blendTree);
			if (_dynBlend != null)
			{
				_blendTreeRoot.ConnectNode("DynBlend", 0, "DynBlendTree");
			}
			else
			{
				_blendTreeRoot.ConnectNode("output", 0, "DynBlendTree");
			}
		}
		else
		{
			_blendTree = (AnimationNodeBlendTree)_blendTreeRoot.GetNode("DynBlendTree");
		}

		if (!_blendTree.HasNode("DynState"))
		{
			_dynTrack = new AnimationNodeStateMachine();
			_blendTree.AddNode("DynState", _dynTrack);
			_blendTree.ConnectNode("output", 0, "DynState");
		}
		else
		{
			_dynTrack = (AnimationNodeStateMachine)_blendTree.GetNode("DynState");
		}

		_dynPlayback = (AnimationNodeStateMachinePlayback)AnimationTree.Get("parameters/DynBlendTree/DynState/playback");
		if (_hasDynBlend)
		{
			_lastNodeName = "DynBlend";
		}
		else
		{
			_lastNodeName = "DynState";
		}

		_lastNodeNameInDynState = "DynState";
		_animationInitialized = true;
		foreach (GsbAnimFile clip in CustomAnimations.Values) ImportCustomAnimation(clip);
		foreach (var (key, source) in _meshLibraries.ToArray()) ApplyMeshAnimationLibrary(key, source.LibraryKey, source.Library, source.Type);

		QueuePostAnimationImport();
		PostAnimationImport();
		ResolveMeshAnimationBindings();
		AnimationReady?.Invoke(this);
	}

	internal void BindDirectAnimationPlayer(AnimationPlayer player)
	{
		_directPlayer = player;
		_animationInitialized = true;
		PlayStartAnimation();
		foreach (GsbAnimFile clip in CustomAnimations.Values) ImportCustomAnimation(clip);
		foreach (var (key, source) in _meshLibraries.ToArray()) ApplyMeshAnimationLibrary(key, source.LibraryKey, source.Library, source.Type);
		PostAnimationImport();
		ResolveMeshAnimationBindings();
		AnimationReady?.Invoke(this);
	}

	internal bool SupportsCustomAnimation(GsbAnimFile clip) => !_animationInitialized ||
		FindAnimationSkeleton((_directPlayer ?? AnimPlay).GetNode((_directPlayer ?? AnimPlay).RootNode), clip.Tracks.Select(track => track.BoneName).ToArray()) != null;

	private void RegisterDirectAlias(string key, string source, bool oneShot, Animation.LoopModeEnum loop)
	{
		if (_directPlayer == null || !_directPlayer.HasAnimation(source)) return;
		const string libraryKey = "runtime_aliases";
		if (!_directPlayer.HasAnimationLibrary(libraryKey)) _directPlayer.AddAnimationLibrary(libraryKey, new AnimationLibrary());
		AnimationLibrary library = _directPlayer.GetAnimationLibrary(libraryKey);
		string name = (oneShot ? "shot_" : "play_") + Convert.ToHexString(Encoding.UTF8.GetBytes(key));
		// Every character of this kind plays the same copy, kept with the clip it was made from: a copy each cost a third of the time a soldier took to appear.
		Animation original = _directPlayer.GetAnimation(source);
		StringName kept = "gsb_alias_" + (int)loop;
		if (!original.HasMeta(kept) || original.GetMeta(kept).As<Animation>() is not { } animation)
		{
			animation = (Animation)original.DuplicateDeep();
			animation.LoopMode = loop;
			original.SetMeta(kept, animation);
		}
		if (library.HasAnimation(name)) library.RemoveAnimation(name);
		library.AddAnimation(name, animation);
		(oneShot ? _directOneShotKeys : _directAnimationKeys)[key] = libraryKey + "/" + name;
		AnimationList.Add(key);
		if (!oneShot && _currentAnimation == key) InternalPlayAnimation(key);
	}

	internal bool TryPlayDirectOneShot(string key)
	{
		if (_directPlayer == null) return false;
		GsbResolveClip(key); // GSB: AnimationClip objects in the world
		string resource = _directOneShotKeys.GetValueOrDefault(key) ?? _directAnimationKeys.GetValueOrDefault(key) ?? key;
		if (CustomAnimations.ContainsKey(key)) resource = "custom_lib_" + CustomKey(key) + "/" + CustomKey(key);
		if (!_directPlayer.HasAnimation(resource)) return false;
		Animation clip = (Animation)_directPlayer.GetAnimation(resource).DuplicateDeep();
		clip.LoopMode = Animation.LoopModeEnum.None;
		if (!double.IsFinite(clip.Length) || clip.Length <= 0 || clip.Length > 3600) return false;
		string[] bones = Enumerable.Range(0, clip.GetTrackCount())
			.Where(track => clip.TrackGetKeyCount(track) > 1)
			.Select(track => clip.TrackGetPath(track).ToString().Split(':'))
			.Select(path => path.Length == 2 ? path[1] : "").ToArray();
		Skeleton3D? skeleton = FindAnimationSkeleton(_directPlayer.GetNode(_directPlayer.RootNode), bones);
		if (skeleton == null) return false;
		if (!GodotObject.IsInstanceValid(_directOverlay) || _directOverlay!.GetParent() != skeleton)
		{
			if (GodotObject.IsInstanceValid(_directOverlay)) _directOverlay!.QueueFree();
			_directOverlay = new DirectAnimationOverlay { Name = "AnimatorOneShot", Active = false };
			skeleton.AddChild(_directOverlay);
			// GSB: the hands on a gun and the first person eye are placed after the clip, not before it.
			if (skeleton.GetNodeOrNull("HeldPose") is { } held) skeleton.MoveChild(held, -1);
		}
		_directOverlay!.PlayClip(clip);
		_pendingDirectOneShot = null;
		return true;
	}

	public void QueuePostAnimationImport()
	{
		_queuePostAnimationImport = true;
	}

	public void PostAnimationImport()
	{
		_queuePostAnimationImport = false;
		if (CurrentAnimation != "")
		{
			InternalPlayAnimation(CurrentAnimation);
		}
	}

	public override void Process(double delta)
	{
		base.Process(delta);
		if (_directPlayer != null) return;
		if (_dynBlend == null || AnimationTree == null)
			return;
		if (!Node.IsInstanceValid(AnimationTree)) return;

		// Smooth step toward target
		float currentValue = (float)AnimationTree.Get(DynBlendPath);
		if (currentValue != _targetDynBlendValue)
		{
			float newValue = Mathf.Lerp(currentValue, _targetDynBlendValue, MathUtils.ExpDecay((float)delta, BlendSpeed));
			if (Mathf.Abs(newValue - _targetDynBlendValue) < 0.0001f)
			{
				newValue = _targetDynBlendValue;
			}
			AnimationTree.Set(DynBlendPath, newValue);
		}

		// Check if pending oneshot became active
		if (_pendingOneShot != null)
		{
			bool isActive = (bool)AnimationTree.Get(GetOneShotActiveParam(_pendingOneShot));
			if (isActive)
			{
				// it's now active
				_currentOneShot = _pendingOneShot;
				_pendingOneShot = null;
			}
		}

		// Check active oneshot
		if (_currentOneShot != null)
		{
			bool isActive = (bool)AnimationTree.Get(GetOneShotActiveParam(_currentOneShot));

			// the animation finished or was aborted
			if (!isActive)
			{
				_dynPlayback.Start("End");
				_targetDynBlendValue = 0f;

				// Snap back to zero dynblend
				AnimationTree.Set(DynBlendPath, 0);
				_currentOneShot = null;
			}
		}
	}

	private static StringName GetOneShotActiveParam(string oneShotPath)
	{
		if (!_oneShotActiveParams.TryGetValue(oneShotPath, out StringName? param))
		{
			param = new StringName(oneShotPath + "/active");
			_oneShotActiveParams[oneShotPath] = param;
		}
		return param;
	}

	[ScriptMethod]
	public void ImportMeshAnimation(string key, MeshAnimationAsset asset)
	{
		InternalImportMeshAnimation(key, asset);
		if (HasAuthority)
		{
			if (!string.IsNullOrEmpty(asset.NetworkedObjectID))
				MeshAnimationBindings = JsonSerializer.Serialize(AnimationAssetList.Where(pair => !string.IsNullOrEmpty(pair.Value.NetworkedObjectID))
					.ToDictionary(pair => pair.Key, pair => pair.Value.NetworkedObjectID, StringComparer.Ordinal));
			Rpc(nameof(NetImportAnimAsset), key, asset.NetworkedObjectID);
		}
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable)]
	private async void NetImportAnimAsset(string key, string animID)
	{
		MeshAnimationAsset? animAsset = (MeshAnimationAsset?)await Root.WaitForNetObjectAsync(animID);

		if (animAsset != null)
		{
			InternalImportMeshAnimation(key, animAsset);
		}
		else
		{
			GSB.PrintWarn(animID, " is not imported");
		}
	}

	internal void InternalImportMeshAnimation(string key, MeshAnimationAsset asset)
	{
		if (string.IsNullOrWhiteSpace(key) || key.Length > 128)
			throw new ArgumentException("Animation assets require a 1-128 character key and at most 64 bindings.");
		if (AnimationAssetList.TryGetValue(key, out MeshAnimationAsset? existing))
		{
			if (existing == asset) return;
			throw new ArgumentException($"Animation asset key already registered: {key}");
		}
		if (AnimationAssetList.Count >= 64) throw new ArgumentException("At most 64 animation assets are supported.");
		_customAnimCounter++;
		AnimationLibrary? prevLib = null;
		string internalKey = "custom_" + _customAnimCounter;
		AnimationAssetList.Add(key, asset);
		asset.LinkTo(this);

		void OnLoaded(Resource res)
		{
			if (res is AnimationLibrary animLib)
			{
				if (prevLib == animLib) return;
				prevLib = animLib;
				_meshLibraries[key] = (internalKey, animLib, asset.AnimationType);
				if (!_animationInitialized) return;
				try { ApplyMeshAnimationLibrary(key, internalKey, animLib, asset.AnimationType); }
				catch (Exception exception) { GSB.PrintWarn($"[Animator] Animation asset rejected: {exception.Message}"); }
			}
		}
		asset.ResourceLoaded += OnLoaded;
		_meshHandlers.Add((asset, OnLoaded));
		if (asset.Resource != null) OnLoaded(asset.Resource);
		else asset.LoadResource();
	}

	internal void ApplyMeshAnimationLibrary(string key, string internalKey, AnimationLibrary source, MeshAnimationAsset.MeshAnimationTypeEnum type)
	{
		AnimationLibrary library = new();
		Animation.LoopModeEnum loop = type switch
		{
			MeshAnimationAsset.MeshAnimationTypeEnum.Looped => Animation.LoopModeEnum.Linear,
			MeshAnimationAsset.MeshAnimationTypeEnum.PingPong => Animation.LoopModeEnum.Pingpong,
			_ => Animation.LoopModeEnum.None
		};
		AnimationPlayer player = _directPlayer ?? AnimPlay;
		if (source.GetAnimationList().Count() > 64) throw new ArgumentException("Animation library exceeds 64 clips.");
		foreach (StringName item in source.GetAnimationList())
		{
			Animation animation = (Animation)source.GetAnimation(item).DuplicateDeep();
			if (_directPlayer != null)
			{
				Node root = player.GetNode(player.RootNode);
				Skeleton3D skeleton = FindAnimationSkeleton(root, []) ?? throw new ArgumentException("Rig skeleton is missing.");
				animation.LoopMode = Animation.LoopModeEnum.None;
				GsbAnimFile clip = GsbAnimFile.FromAnimation(key + "/" + item, animation,
					Enumerable.Range(0, skeleton.GetBoneCount()).Select(index => skeleton.GetBoneName(index).ToString()));
				animation = clip.CreateAnimation(root.GetPathTo(skeleton).ToString());
			}
			else PreprocessAnimation(animation);
			animation.LoopMode = loop;
			library.AddAnimation(item, animation);
		}
		if (player.HasAnimationLibrary(internalKey)) player.RemoveAnimationLibrary(internalKey);
		player.AddAnimationLibrary(internalKey, library);
		if (_directPlayer == null)
		{
			if (AnimationTree.HasAnimationLibrary(internalKey)) AnimationTree.RemoveAnimationLibrary(internalKey);
			AnimationTree.AddAnimationLibrary(internalKey, library);
		}
		foreach (StringName item in library.GetAnimationList())
		{
			string publicKey = key + "/" + item;
			string resourceKey = internalKey + "/" + item;
			if (type == MeshAnimationAsset.MeshAnimationTypeEnum.OneShot || type == MeshAnimationAsset.MeshAnimationTypeEnum.OneShotImpluse)
				ImportOneShotAnimationRaw(publicKey, resourceKey, type == MeshAnimationAsset.MeshAnimationTypeEnum.OneShotImpluse);
			else ImportAnimationRaw(publicKey, resourceKey, loop);
		}
		if (_currentAnimation.StartsWith(key + "/", StringComparison.Ordinal)) InternalPlayAnimation(_currentAnimation);
		if (_pendingDirectOneShot != null) TryPlayDirectOneShot(_pendingDirectOneShot);
	}

	internal void ImportAnimationRaw(string animationKey, string animationName, Godot.Animation.LoopModeEnum loopMode = Godot.Animation.LoopModeEnum.Linear)
	{
		if (_directPlayer != null) { RegisterDirectAlias(animationKey, animationName, false, loopMode); return; }
		string filteredAnimKey = animationKey.Replace('/', '_');
		if (_dynTrack.HasNode(filteredAnimKey))
		{
			// already exists
			return;
		}

		AnimationList.Add(animationKey);

		// Create animation node
		AnimationNodeAnimation animationNode = new()
		{
			Animation = animationName,
			LoopMode = loopMode
		};
		_dynTrack.AddNode(filteredAnimKey, animationNode, new Vector2(0, 200));

		// Start -> AnimKey -> End
		_dynTrack.AddTransition("Start", filteredAnimKey, new()
		{
			AdvanceMode = AnimationNodeStateMachineTransition.AdvanceModeEnum.Auto
		});
		_dynTrack.AddTransition(filteredAnimKey, "End", new()
		{
			AdvanceMode = AnimationNodeStateMachineTransition.AdvanceModeEnum.Auto,
			SwitchMode = AnimationNodeStateMachineTransition.SwitchModeEnum.AtEnd,
		});
	}

	internal void ImportOneShotAnimationRaw(string animationKey, string animationName, bool impluse = false)
	{
		if (_directPlayer != null) { RegisterDirectAlias(animationKey, animationName, true, Animation.LoopModeEnum.None); return; }
		string oneshotKey = animationKey.Replace('/', '_') + "_oneshot";
		string animKey = animationKey.Replace('/', '_') + "_anim";
		if (_blendTree.HasNode(oneshotKey) || _blendTree.HasNode(animKey))
		{
			// already exists
			return;
		}
		AnimationList.Add(animationKey);

		AnimationNodeAnimation animationNode = new() { Animation = animationName };

		AnimationNodeBlendTree targetTree = _blendTreeRoot;

		if (!impluse)
		{
			targetTree = _blendTree;
		}
		else
		{
			_impluseOneShots.Add(animationKey);
		}

		// Animation -> OneShot
		AnimationNodeOneShot animationOneShot = new();
		targetTree.AddNode(animKey, animationNode, new Vector2(0, 100));
		targetTree.AddNode(oneshotKey, animationOneShot, new Vector2(100, 100));
		targetTree.ConnectNode(oneshotKey, 1, animKey);

		// Disconnect previous output
		targetTree.DisconnectNode("output", 0);
		if (!impluse)
		{
			// OneShot -> Last node in DynState
			targetTree.ConnectNode(oneshotKey, 0, _lastNodeNameInDynState);
		}
		else
		{
			// OneShot -> Last node
			targetTree.ConnectNode(oneshotKey, 0, _lastNodeName);
		}
		// Oneshot -> output
		targetTree.ConnectNode("output", 0, oneshotKey);

		Godot.Animation anim = AnimationTree.GetAnimation(animationName);
		animationOneShot.FilterEnabled = true;

		// Filter only nodes that have at least one track with more than 1 key
		for (int i = 0; i < anim.GetTrackCount(); i++)
		{
			if (anim.TrackGetKeyCount(i) > 1)
			{
				animationOneShot.SetFilterPath(anim.TrackGetPath(i), true);
			}
		}

		if (impluse)
		{
			_lastNodeName = oneshotKey;
		}
		else
		{
			_lastNodeNameInDynState = oneshotKey;
		}
	}

	private static void PreprocessAnimation(Animation anim)
	{
		// Get all track paths in the animation
		for (int i = anim.GetTrackCount() - 1; i >= 0; i--)
		{
			string trackPath = anim.TrackGetPath(i);
			Animation.TrackType trackType = anim.TrackGetType(i);

			if (trackType != Animation.TrackType.Position3D &&
				trackType != Animation.TrackType.Rotation3D &&
				trackType != Animation.TrackType.Scale3D)
			{
				// Remove non-transform tracks
				anim.RemoveTrack(i);
				continue;
			}

			if (!trackPath.Contains("Skeleton3D:"))
			{
				// Remove tracks that don't target skeleton bones
				anim.RemoveTrack(i);
			}
		}
	}

	internal void SetTrackEnabled(string trackName, bool enabled)
	{
		string[] anims = AnimationTree.GetAnimationList();
		foreach (string animName in anims)
		{
			Godot.Animation anim = AnimationTree.GetAnimation(animName);
			for (int i = 0; i < anim.GetTrackCount(); i++)
			{
				string path = anim.TrackGetPath(i).ToString();
				if (path.Contains(trackName))
				{
					anim.TrackSetEnabled(i, enabled);
				}
			}
		}
	}

	[ScriptMethod]
	public string[] GetAnimationNames() => (_directPlayer?.GetAnimationList() ?? [])
		.Where(name => !name.StartsWith("custom_lib_", StringComparison.Ordinal))
		.Concat(AnimationList).Concat(CustomAnimations.Keys).Distinct(StringComparer.Ordinal)
		.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();

	[ScriptMethod]
	public void PlayAnimation(string animationKey)
	{
		InternalPlayAnimation(animationKey);

		if (HasAuthority)
		{
			Rpc(nameof(NetPlayAnimation), animationKey);
		}
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable)]
	private void NetPlayAnimation(string animationKey)
	{
		InternalPlayAnimation(animationKey);
	}

	private void InternalPlayAnimation(string animationKey)
	{
		if (_currentAnimation != animationKey)
		{
			_currentAnimation = animationKey;
			OnPropertyChanged(nameof(CurrentAnimation));
		}
		if (!_animationInitialized) return;
		AbortCurrentOneShot();
		GsbResolveClip(animationKey); // GSB: AnimationClip objects in the world
		if (CustomAnimations.TryGetValue(animationKey, out GsbAnimFile? custom))
		{
			InternalPlayCustomAnimation(custom);
			return;
		}
		string directKey = _directAnimationKeys.GetValueOrDefault(animationKey) ?? animationKey;
		if (_directPlayer != null && _directPlayer.HasAnimation(directKey))
		{
			_directAnimationActive = true;
			_directPlayer.SpeedScale = 1;
			_directPlayer.Play(directKey);
			return;
		}
		if (_directAnimationActive) _directPlayer?.Stop();
		_directAnimationActive = false;
		if (_directPlayer != null) return; // Await clip/alias readiness; never drive the disabled legacy tree.
		string filteredAnimKey = animationKey.Replace('/', '_');

		AbortCurrentOneShot();

		_dynPlayback.Stop();

		// Call on next frame, wait for stop to run properly
		Callable.From(() =>
		{
			if (!_animationInitialized || _currentAnimation != animationKey) return;
			if (_dynTrack.HasNode(filteredAnimKey))
			{
				_dynPlayback.Start(filteredAnimKey);
			}
			_targetDynBlendValue = 1;
		}).CallDeferred();
	}

	[ScriptMethod]
	public void PlayOneShotAnimation(string animationKey)
	{
		Rpc(nameof(NetPlayOneShotAnimation), animationKey);
	}

	[NetRpc(AuthorityMode.Authority, CallLocal = true, TransferMode = TransferMode.Reliable)]
	private void NetPlayOneShotAnimation(string animationKey)
	{
		if (_directPlayer != null)
		{
			if (!TryPlayDirectOneShot(animationKey)) _pendingDirectOneShot = animationKey;
			return;
		}
		if (!_animationInitialized) return;
		if (!AnimationList.Contains(animationKey)) { return; }
		string filteredAnimKey = animationKey.Replace('/', '_');

		string oneshotPath = "parameters/" + filteredAnimKey + "_oneshot";
		if (!_impluseOneShots.Contains(animationKey))
		{
			// Non impluse animation
			oneshotPath = "parameters/DynBlendTree/" + filteredAnimKey + "_oneshot";
		}
		_dynPlayback.Start("End");

		_targetDynBlendValue = 1;
		AbortCurrentOneShot();

		AnimationTree.Set(oneshotPath + "/request", (int)AnimationNodeOneShot.OneShotRequest.Fire);

		_pendingOneShot = oneshotPath;
	}

	[ScriptMethod]
	public void StopAnimation()
	{
		if (_targetDynBlendValue == 0 && !_directAnimationActive && _currentAnimation.Length == 0) return;
		InternalStopAnimation();

		if (HasAuthority)
		{
			Rpc(nameof(NetStopAnimation));
		}
	}

	[ScriptMethod]
	public void StopOneShotAnimation()
	{
		AbortCurrentOneShot();

		if (HasAuthority)
		{
			Rpc(nameof(NetAbortOneShot));
		}
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable)]
	private void NetStopAnimation()
	{
		InternalStopAnimation();
	}


	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable)]
	private void NetAbortOneShot()
	{
		AbortCurrentOneShot();
	}

	private void InternalStopAnimation()
	{
		if (_currentAnimation.Length != 0)
		{
			_currentAnimation = "";
			OnPropertyChanged(nameof(CurrentAnimation));
		}
		if (_directAnimationActive) _directPlayer?.Stop();
		_directAnimationActive = false;
		// Stop Dyn playback & Reset blend value to zero
		_targetDynBlendValue = 0;
	}

	private void AbortCurrentOneShot()
	{
		_directOverlay?.StopClip();
		_pendingDirectOneShot = null;
		if (_directPlayer != null) return;
		if (_pendingOneShot != null && AnimationTree != null)
			AnimationTree.Set(_pendingOneShot + "/request", (int)AnimationNodeOneShot.OneShotRequest.Abort);
		_pendingOneShot = null;
		if (_currentOneShot != null)
		{
			AnimationTree?.Set(_currentOneShot + "/request", (int)AnimationNodeOneShot.OneShotRequest.Abort);
			_currentOneShot = null;
		}
	}

	// ============================================================================
	// Custom animations (.gsbanim)
	// ============================================================================

	[ScriptMethod]
	public void PlayCustomAnimation(string animName)
	{
		if (!CustomAnimations.TryGetValue(animName, out GsbAnimFile? anim))
		{
			GSB.PrintWarn($"[Animator] Custom animation not found: {animName}");
			return;
		}

		InternalPlayAnimation(animName);

		if (HasAuthority)
		{
			Rpc(nameof(NetPlayCustomAnimation), animName);
		}
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable)]
	private void NetPlayCustomAnimation(string animName)
	{
		// Keep the requested state when reliable clip data is still being applied.
		InternalPlayAnimation(animName);
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable)]
	internal void NetRecvCustomAnimations(byte[][] raws, string[] names)
	{
		if (raws.Length != names.Length || names.Length > 64) return;
		for (int i = 0; i < names.Length; i++)
		{
			try
			{
				if (raws[i].Length > GsbAnimFile.MaxFileSizeBytes) continue;
				GsbAnimFile? anim = JsonSerializer.Deserialize<GsbAnimFile>(Encoding.UTF8.GetString(raws[i]));
				if (anim != null && names[i] == anim.AnimationName && anim.TryValidate(null, out _))
				{
					RegisterCustomAnimation(anim);
				}
			}
			catch (Exception ex)
			{
				GSB.PrintErr($"[Animator] Failed to deserialize custom animation {names[i]}: {ex.Message}");
			}
		}
	}

	internal void RegisterCustomAnimation(GsbAnimFile anim)
	{
		if (!anim.TryValidate(null, out string error)) throw new ArgumentException(error);
		CustomAnimations[anim.AnimationName] = anim;
		if (_animationInitialized)
		{
			ImportCustomAnimation(anim);
			if (_currentAnimation == anim.AnimationName) InternalPlayAnimation(_currentAnimation);
		}
	}

	private void InternalPlayCustomAnimation(GsbAnimFile anim)
	{
		string filteredKey = CustomKey(anim.AnimationName);
		if (_directPlayer != null)
		{
			string key = "custom_lib_" + filteredKey + "/" + filteredKey;
			if (!_directPlayer.HasAnimation(key)) ImportCustomAnimation(anim);
			if (_directPlayer.HasAnimation(key))
			{
				_directAnimationActive = true;
				_directPlayer.SpeedScale = 1;
				_directPlayer.Play(key);
			}
			return;
		}

		if (!_dynTrack.HasNode(filteredKey))
		{
			ImportCustomAnimation(anim);
		}

		AbortCurrentOneShot();
		_dynPlayback.Stop();

		Callable.From(() =>
		{
			if (!_animationInitialized || _currentAnimation != anim.AnimationName) return;
			if (_dynTrack.HasNode(filteredKey))
			{
				_dynPlayback.Start(filteredKey);
			}
			_targetDynBlendValue = 1;
		}).CallDeferred();
	}

	private void ImportCustomAnimation(GsbAnimFile anim)
	{
		AnimationPlayer player = _directPlayer ?? AnimPlay;
		Node root = player.GetNode(player.RootNode);
		Skeleton3D? skeleton = FindAnimationSkeleton(root, anim.Tracks.Select(track => track.BoneName).ToArray());
		if (skeleton == null || !anim.TryValidate(Enumerable.Range(0, skeleton.GetBoneCount()).Select(skeleton.GetBoneName).Select(name => name.ToString()), out _))
		{
			GSB.PrintWarn($"[Animator] Clip {anim.AnimationName} does not match this rig's bones.");
			return;
		}
		string filteredKey = CustomKey(anim.AnimationName);
		string internalKey = "custom_lib_" + filteredKey;
		if (player.HasAnimationLibrary(internalKey)) player.RemoveAnimationLibrary(internalKey);

		// Create a Godot.Animation from the bone track data
		Godot.Animation godotAnim = anim.CreateAnimation(root.GetPathTo(skeleton).ToString());

		// Create a temporary AnimationLibrary and register it
		AnimationLibrary animLib = new();
		animLib.AddAnimation(filteredKey, godotAnim);

		player.AddAnimationLibrary(internalKey, animLib);
		if (_directPlayer != null) { AnimationList.Add(anim.AnimationName); return; }
		if (AnimationTree.HasAnimationLibrary(internalKey)) AnimationTree.RemoveAnimationLibrary(internalKey);
		AnimationTree.AddAnimationLibrary(internalKey, animLib);
		if (_dynTrack.HasNode(filteredKey)) return;

		// Import into the state machine
		AnimationList.Add(anim.AnimationName);
		AnimationNodeAnimation animationNode = new()
		{
			Animation = internalKey + "/" + filteredKey,
			LoopMode = anim.Loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None
		};
		_dynTrack.AddNode(filteredKey, animationNode, new Vector2(0, 200));
		_dynTrack.AddTransition("Start", filteredKey, new()
		{
			AdvanceMode = AnimationNodeStateMachineTransition.AdvanceModeEnum.Auto
		});
		_dynTrack.AddTransition(filteredKey, "End", new()
		{
			AdvanceMode = AnimationNodeStateMachineTransition.AdvanceModeEnum.Auto,
			SwitchMode = AnimationNodeStateMachineTransition.SwitchModeEnum.AtEnd,
		});
	}

	private static string CustomKey(string name) => "custom_" + Convert.ToHexString(Encoding.UTF8.GetBytes(name));

	private static Skeleton3D? FindAnimationSkeleton(Node root, string[] bones)
	{
		if (root is Skeleton3D skeleton && bones.All(bone => skeleton.FindBone(bone) >= 0)) return skeleton;
		foreach (Node child in root.GetChildren())
		{
			Skeleton3D? found = FindAnimationSkeleton(child, bones);
			if (found != null) return found;
		}
		return null;
	}

	// We need this for now since memory pack doesn't like dictionaries in release builds
	[MemoryPackable]
	public partial class AnimationKeyVal
	{
		public string Key { get; set; } = "";
		public string ID { get; set; } = "";
	}
}
