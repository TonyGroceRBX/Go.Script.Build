// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
#if CREATOR
using GoScriptBuild.Creator.Properties;
using GoScriptBuild.Datamodel.Creator;
using System.IO;
#endif
using GoScriptBuild.Datamodel;
using GoScriptBuild.Datamodel.Resources;
using GoScriptBuild.Scripting.Luau;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Mesh = Godot.Mesh;
using System.Diagnostics.CodeAnalysis;
using System.Reflection.Metadata;
using GoScriptBuild.Extensions;

namespace GoScriptBuild.Shared;

public sealed partial class Globals : Node
{
	public static readonly string MainEndpoint = BrandConfig.MainEndpoint;
	public static readonly string ApiEndpoint = BrandConfig.ApiEndpoint;

	/// <summary>
	/// Builds a website API URL. Do not use PathJoin on the endpoint: it keeps both slashes
	/// (https://goscriptbuild.com//v1/...), and the site answers 404/405 to those paths.
	/// </summary>
	public static string ApiUrl(string path) => ApiEndpoint.TrimEnd('/') + "/" + path.TrimStart('/');

	/// <summary>Same rule for the main website (pages and /api/ routes).</summary>
	public static string MainUrl(string path) => MainEndpoint.TrimEnd('/') + "/" + path.TrimStart('/');
	public const float AlphaThreshold = 0.025f;

	public const string ToolboxFolderName = "toolbox";
#if CREATOR
	public const string ProjectMetaFileName = "project.gsbproj";
	public const string ProjectIndexName = "file-lock.json";
	public const string ProjectInputMapName = "input.json";
	public const string ModelFileExtension = "model";
	public static readonly string[] ScriptFileExtensions = ["lua", "luau"];
	public static readonly List<System.Diagnostics.Process> _creatorChildProcesses = [];
	public static readonly List<int> _creatorChildProcessPids = [];
	public static void RegisterChildProcess(System.Diagnostics.Process process) => _creatorChildProcesses.Add(process);
	public static void RegisterChildProcessPid(int pid)
	{
		if (pid > 0) _creatorChildProcessPids.Add(pid);
	}
#endif

	/// <summary>Kills every child process the Creator spawned. Safe to call from any build (no-op outside the Creator).</summary>
	public static void KillAllChildProcesses()
	{
#if CREATOR
		foreach (var p in _creatorChildProcesses)
		{
			try
			{
				if (!p.HasExited) p.Kill(true);
			}
			catch { }
		}
		_creatorChildProcesses.Clear();
		foreach (var pid in _creatorChildProcessPids)
		{
			try
			{
				OS.Kill(pid);
			}
			catch { }
		}
		_creatorChildProcessPids.Clear();
#endif
	}

	public static Globals Singleton { get; private set; } = null!;
	private const string DatamodelScenesPath = "res://scenes/datamodel/";
#if CREATOR
	private const string PropertiesPath = "res://scenes/creator/properties/";
	private const string SubViewPropertiesPath = "res://scenes/creator/properties/subviews/";
	private const string DatamodelIconsPath = "res://assets/textures/datamodel/";
#endif
	private const string ShapesMeshesPath = "res://resources/shapes/meshes/";
	private const string SkyboxesPath = "res://resources/materials/skyboxes/";
	private const string UIIconsPath = "res://assets/textures/ui-icons/";

	public Globals()
	{
		Singleton = this;
	}

	public readonly static Dictionary<string, PackedScene> CachedScenes = [];
	private static readonly Dictionary<string, PackedScene> _scenesCache = [];
#if CREATOR
	private static readonly Dictionary<string, PackedScene> _propertiesCache = [];
	private static readonly Dictionary<string, PackedScene> _subViewPropertiesCache = [];
#endif
	private static readonly Dictionary<string, Texture2D> _iconsCache = [];
	private static readonly Dictionary<string, Texture2D> _uiIconsCache = [];
	private static readonly Dictionary<string, (Mesh, Shape3D)> _shapesCache = [];
	private static readonly Dictionary<string, Material> _skyboxesCache = [];

	private static readonly Dictionary<(Part.PartMaterialEnum, bool, string), Material> _materialCache = [];
	private static readonly HashSet<string> _missingResources = [];
	private readonly PriorityQueue<ScheduledWait, (ulong Target, ulong Order)> _waitQueue = new();
	private ulong _nextWaitOrder;
	private bool _processingWaits;
	private static bool _isExiting = false;
	private static int _backgroundTasks;

	public static bool IsExiting => _isExiting;

	public const string BuiltInFontLocation = "res://assets/fonts/built-in";
	// CC0 (Kenney) audio only.
	public const string BuiltInAudioLocation = "res://assets/audio/cc0";
	public const float MobileScale = 2.5f;
	public static string AppVersion { get; private set; } = "";
	public static string MajorAppVersion { get; private set; } = "1";
	public static Node? CurrentAppEntryNode { get; private set; }
	public static AppEntryEnum CurrentAppEntry { get; private set; }

	/// <summary>
	/// Determine RPC logging. "rpclog" can be set in feature flags to turn this on
	/// </summary>
	public static bool UseLogRPC { get; private set; } = false;
	/// <summary>
	/// Determine network stack trace logging in network errors, useful if you want to see where RPC was called from in the origin.
	/// "nettrace" can be set in feature flags to turn this on (only on the error issuer is needed). This do consume a portion of bandwidth
	/// </summary>
	public static bool UseNetTrace { get; private set; } = false;
	/// <summary>
	/// Determine no http mode, Can be used to disable http entirely
	/// "nohttp" can be set in feature flags to turn this on
	/// </summary>
	public static bool UseNoHttp { get; private set; } = false;
	/// <summary>
	/// Determine if node will be enabled, this can be disabled in non Godot environment (eg. unit tests)
	/// </summary>
	public static bool UseNodes { get; set; } = true;
	/// <summary>
	/// Check if is currently running inside Godot Editor
	/// </summary>
	public static bool IsInGDEditor { get; private set; } = false;
	/// <summary>
	/// Check if this build is a beta build
	/// </summary>
	public static bool IsBetaBuild { get; private set; } = false;
	/// <summary>
	/// Check if this build is a server build
	/// </summary>
	public static bool IsServerBuild { get; private set; } = false;
	/// <summary>
	/// Check if this build is a mobile build
	/// </summary>
	public static bool IsMobileBuild { get; private set; } = false;
	/// <summary>
	/// Check if headless <3
	/// </summary>
	public static bool IsHeadless { get; private set; } = false;
	public static string RenderingMethod { get; private set; } = "";
	/// <summary>
	/// Check if Godot is available, this can be false in unit testing environments
	/// </summary>
	public static bool GDAvailable { get; private set; } = false;

	public static event Action? BeforeQuit;
	public static event Action<InputEvent>? GodotInputEvent;
	public static event Action<double>? GodotProcess;
	public static event Action<double>? GodotPhysicsProcess;
	public static event Action<int>? GodotNotification;

	private readonly static ConcurrentDictionary<string, Type> _typesCache = [];

	static Globals()
	{
		NativeLibrary.SetDllImportResolver(Assembly.GetExecutingAssembly(), DllImportResolver);

		BaseAsset.RegisterGeneratedAssetTypes();
		ScriptInterfaceInvokers.RegisterGenerated();
	}

	public override void _EnterTree()
	{
		UseLogRPC = OS.HasFeature("rpclog");
		UseNetTrace = OS.HasFeature("nettrace");
		UseNoHttp = OS.HasFeature("nohttp");
		IsServerBuild = OS.HasFeature("server");
		IsInGDEditor = OS.HasFeature("editor");
		IsMobileBuild = OS.HasFeature("mobile");
		IsBetaBuild = OS.HasFeature("beta") && !(IsMobileBuild && !OS.IsDebugBuild());
		IsHeadless = DisplayServer.GetName() == "headless";
		RenderingMethod = RenderingServer.GetCurrentRenderingMethod();

		GDAvailable = true;

		AppVersion = (string)ProjectSettings.GetSetting("application/config/version");

#if !PRODUCTION
		AppVersion += "+dev";
#endif

		GSB.Print($"GoScriptBuild v{AppVersion}");
		GSB.Print(BrandConfig.MainEndpoint);
		GSB.Print("-- System Info --");
		GSB.Print("OS Name: ", OS.GetName() + " " + OS.GetVersionAlias());
		GSB.Print("Architecture: ", OS.GetProcessorName(), " cores: ", OS.GetProcessorCount());
		GSB.Print("Video adapter: ", OS.GetVideoAdapterDriverInfo().Join(", "));
		GSB.Print("----");

		GetTree().AutoAcceptQuit = false;
		GetTree().QuitOnGoBack = false;

		// Link with GoScriptBuild's Private API Components
		// NOTE: If you wanted to implement your own, search for "MissingComponentException" to see which part requires it.
#if GSB_PRIVATE_API
		GoScriptBuild.Private.PrivateNode pv = new();
		AddChild(pv);
#endif

		RuntimeExtensions.Initialize();

		// Initialize Native
		try
		{
			NativeBinHelper.Init();
		}
		catch (Exception ex)
		{
			GSB.PrintErr("Failure initializing native: ", ex);
		}

#if CREATOR
		string creatorPath = ProjectSettings.GlobalizePath("user://creator");
		if (!Directory.Exists(creatorPath))
		{
			Directory.CreateDirectory(creatorPath);
		}
#endif
	}

	public override void _Process(double delta)
	{
		if (_isExiting) return;
		GodotProcess?.Invoke(delta);
		Dynamic.FlushTransformUpdates();
		base._Process(delta);
	}

	public override void _PhysicsProcess(double delta)
	{
		if (_isExiting) return;
		GodotPhysicsProcess?.Invoke(delta);
		base._PhysicsProcess(delta);
	}

	public override void _Input(InputEvent @event)
	{
		GodotInputEvent?.Invoke(@event);
		base._Input(@event);
	}

	public static T LoadInstance<T>(World? root = null, Action<T>? preInit = null) where T : Instance
	{
		Action<NetworkedObject>? wrapped = preInit == null ? null : netObj => preInit((T)netObj);
		return (T)LoadNetworkedObject(typeof(T).Name, root, wrapped)!;
	}

	public static T? LoadInstance<T>(string className, World? root = null, Action<T>? preInit = null) where T : Instance
	{
		Action<NetworkedObject>? wrapped = preInit == null ? null : netObj => preInit((T)netObj);
		return (T?)LoadNetworkedObject(className, root, wrapped);
	}

	[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
	private static Type? GetTypeByName(string className)
	{
		if (_typesCache.TryGetValue(className, out Type? t))
			return t;

		if (TypeRegistry.InstantiableTypes.TryGetValue(className, out t))
		{
			_typesCache[className] = t;
			return t;
		}

		string[] namespacesToCheck =
		[
			"GoScriptBuild.Datamodel.",
		"GoScriptBuild.Datamodel.Services.",
		"GoScriptBuild.Datamodel.Creator.",
		"GoScriptBuild.Datamodel.Resources.",
	];

		foreach (string ns in namespacesToCheck)
		{
			t = Type.GetType(ns + className);
			if (t != null)
			{
				_typesCache[className] = t;
				return t;
			}
		}
		return null;
	}

	public static NetworkedObject? LoadNetworkedObject(string className, World? root = null, Action<NetworkedObject>? preInit = null)
	{
		Type? type = GetTypeByName(className);
		if (type != null)
		{
			object? obj = Activator.CreateInstance(type);
			if (obj is NetworkedObject netObj)
			{
				netObj.NameOverride = className;
				preInit?.Invoke(netObj);
				netObj.Root = root!;
				return netObj;
			}
		}

		return null;
	}

	public static Node? LoadNetworkedObjectScene(string className)
	{
		PackedScene? packedScene = LoadCachedResource(_scenesCache, className, $"{DatamodelScenesPath}{className}.tscn");
		Node? scene = packedScene?.Instantiate<Node>();
		scene?.SceneFilePath = "";
		return scene;
	}

#if CREATOR
	public static IProperty LoadProperty(Type type, string? overridePropertyType = null)
	{
		string cacheToLoad;

		if (overridePropertyType != null)
			cacheToLoad = overridePropertyType;
		else if (type.IsEnum)
			cacheToLoad = "Enum";
		else if (type.IsAssignableTo(typeof(BaseAsset)))
			cacheToLoad = "BaseAsset";
		else if (type.IsAssignableTo(typeof(Instance)))
			cacheToLoad = "Instance";
		else if (type.IsArray)
			cacheToLoad = type.GetElementType()!.Name + "Array";
		else
			cacheToLoad = type.Name;

		PackedScene packedScene = ForceLoadResource(_propertiesCache, cacheToLoad, $"{PropertiesPath}{cacheToLoad}Property.tscn");
		return packedScene.Instantiate<IProperty>();
	}

	public static IPropertySubview? LoadSubviewProperty(Type type)
	{
		string cacheToLoad = type.Name;
		PackedScene? packedScene = LoadCachedResource(_subViewPropertiesCache, cacheToLoad, $"{SubViewPropertiesPath}{cacheToLoad}Subview.tscn");
		return packedScene?.Instantiate<IPropertySubview>();
	}
#endif

#if CREATOR
	public static Texture2D LoadIcon(string className)
	{
		return LoadCachedTexture(_iconsCache, className, DatamodelIconsPath, "Unknown");
	}
#endif

	public static Texture2D LoadUIIcon(string iconName)
	{
		return LoadCachedTexture(_uiIconsCache, iconName, UIIconsPath, "empty");
	}

	public static (Mesh, Shape3D) LoadShape(string shapeName)
	{
		if (_shapesCache.TryGetValue(shapeName, out (Mesh, Shape3D) cachedShape))
		{
			return cachedShape;
		}

		string path = $"{ShapesMeshesPath}{shapeName}.tres";
		Mesh mesh = ResourceLoader.Load<Mesh>(path, cacheMode: ResourceLoader.CacheMode.IgnoreDeep) ?? throw new KeyNotFoundException($"Shape '{shapeName}' was not found at '{path}'.");
		Shape3D shape = CreateShape(mesh, shapeName);
		(Mesh, Shape3D) loadedShape = (mesh, shape);
		_shapesCache[shapeName] = loadedShape;
		return loadedShape;
	}

	public static Material LoadMaterial(Part.PartMaterialEnum material, float alpha, string variant = "")
	{
		bool isOpaque = alpha >= 1.0f - AlphaThreshold;
		variant = GoScriptBuild.Materials.MaterialVariants.Resolve(material, variant);

		if (_materialCache.TryGetValue((material, isOpaque, variant), out Material? mat))
		{
			return mat;
		}

		if (variant != "") return _materialCache[(material, isOpaque, variant)] = GoScriptBuild.Materials.MaterialVariants.MakeMaterial(LoadMaterial(material, alpha), material, variant, isOpaque);

		mat = ResourceLoader.Load<Material>($"res://resources/materials/parts/{material}.tres", cacheMode: ResourceLoader.CacheMode.Ignore);
		if (!isOpaque && mat is ShaderMaterial shadMat && shadMat.Shader.ResourcePath.EndsWith("part.gdshader"))
		{
			shadMat.Shader = ResourceLoader.Load<Shader>("res://resources/shaders/part/part_transparent.gdshader");
		}
		_materialCache[(material, isOpaque, "")] = mat;
		return mat;
	}

	public static void SetNormalMapsEnabled(bool enabled)
	{
		foreach (var mat in _materialCache.Values)
		{
			if (mat is ShaderMaterial shaderMat)
			{
				shaderMat.SetShaderParameter("use_normal_texture", enabled);
			}
		}
	}

	public static Material LoadSkybox(string materialName)
	{
		return ForceLoadResource(_skyboxesCache, materialName, $"{SkyboxesPath}{materialName}.tres");
	}

	private static TResource? LoadCachedResource<TResource>(Dictionary<string, TResource> cache, string key, string path) where TResource : Resource
	{
		if (cache.TryGetValue(key, out TResource? cachedResource))
		{
			return cachedResource;
		}

		if (_missingResources.Contains(path))
		{
			return null;
		}

		if (!ResourceLoader.Exists(path))
		{
			_missingResources.Add(path);
			return null;
		}

		TResource resource = ResourceLoader.Load<TResource>(path, cacheMode: ResourceLoader.CacheMode.IgnoreDeep) ?? throw new InvalidOperationException($"Failed to load resource at '{path}'.");
		cache[key] = resource;
		return resource;
	}

	private static TResource ForceLoadResource<TResource>(Dictionary<string, TResource> cache, string key, string path) where TResource : Resource
	{
		return LoadCachedResource(cache, key, path) ?? throw new KeyNotFoundException($"Resource '{key}' was not found at '{path}'.");
	}

	private static Texture2D LoadCachedTexture(Dictionary<string, Texture2D> cache, string key, string directoryPath, string fallbackKey)
	{
		if (cache.TryGetValue(key, out Texture2D? cachedTexture))
		{
			return cachedTexture;
		}

		string? path = ResolveTexturePath(directoryPath, key);
		if (path == null)
		{
			if (key == fallbackKey)
			{
				throw new KeyNotFoundException($"Texture '{fallbackKey}' was not found in '{directoryPath}'.");
			}

			Texture2D fallbackTexture = LoadCachedTexture(cache, fallbackKey, directoryPath, fallbackKey);
			cache[key] = fallbackTexture;
			return fallbackTexture;
		}

		Texture2D texture = ResourceLoader.Load<Texture2D>(path, cacheMode: ResourceLoader.CacheMode.IgnoreDeep) ?? throw new InvalidOperationException($"Failed to load texture at '{path}'.");
		cache[key] = texture;
		return texture;
	}

	private static string? ResolveTexturePath(string directoryPath, string name)
	{
		string svgPath = $"{directoryPath}{name}.svg";
		if (ResourceLoader.Exists(svgPath))
		{
			return svgPath;
		}

		string pngPath = $"{directoryPath}{name}.png";
		if (ResourceLoader.Exists(pngPath))
		{
			return pngPath;
		}

		return null;
	}

	private static Shape3D CreateShape(Mesh mesh, string shapeName)
	{
		if (shapeName == "Truss" || shapeName == "Frame")
		{
			return new BoxShape3D();
		}

		if (mesh is ArrayMesh)
		{
			ConcavePolygonShape3D concave = new();
			concave.SetFaces(mesh.GetFaces());
			return concave;
		}

		return mesh.CreateConvexShape();
	}

	public static Dictionary<string, string> ReadCmdArgs()
	{
		Dictionary<string, string> result = [];
		string[] args = [.. OS.GetCmdlineArgs(), .. OS.GetCmdlineUserArgs()];

		for (int i = 0; i < args.Length; i++)
		{
			string arg = args[i];

			if (arg.StartsWith('-'))
			{
				string key = arg.TrimStart('-');
				string value = "";

				// If next arg exists and is not another flag, treat it as value
				if (i + 1 < args.Length && !args[i + 1].StartsWith('-'))
				{
					value = args[i + 1];
					i++;
				}

				result[key] = value;
			}
			else if (arg.StartsWith("goscriptbuild://", StringComparison.OrdinalIgnoreCase))
			{
				// Positional website join or edit link.
				result["deeplink"] = arg;
			}
		}

		return result;
	}

	/// <summary>
	/// Join links carry a one-use game ticket. Edit links carry no credentials.
	/// Returns null if URI is not a valid deeplink.
	/// </summary>
	public static (string Action, uint PlaceId, string? Ticket, string? Address, int Port)? ParseDeeplink(string uri)
	{
		if (!Uri.TryCreate(uri, UriKind.Absolute, out var u) || u.Scheme != "goscriptbuild" ||
			u.UserInfo.Length != 0 || u.Port != -1 || u.Fragment.Length != 0 ||
			!uint.TryParse(u.AbsolutePath.Trim('/'), out uint placeId) || placeId is 0 or > int.MaxValue) return null;
		// In goscriptbuild://join/123 the action is the authority, not part of the path.
		if (u.Host == "edit") return ("edit", placeId, null, null, 0);
		if (u.Host != "join") return null;
		var query = System.Web.HttpUtility.ParseQueryString(u.Query);
		if (query["token"] != null || !int.TryParse(query["port"], out int port) ||
			!ValidJoin(query["ticket"], query["address"], port)) return null;
		return ("join", placeId, query["ticket"], query["address"], port);
	}

	public static (Guid Server, int Place, string Lobby, string Ticket)? ParseHostedJoin(string? link)
	{
		if (link == null || !link.StartsWith("goscriptbuild://join?", StringComparison.OrdinalIgnoreCase) ||
			!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Fragment.Length != 0) return null;
		var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
		if (query.Count != 4 || !Guid.TryParseExact(query["serverId"], "D", out var id) ||
			!int.TryParse(query["placeId"], out int place) || place <= 0 || !IsJoinTicket(query["ticket"]) ||
			query.GetValues("eosLobbyId") is not [string lobby] || lobby.Length is < 1 or > 128 ||
			string.IsNullOrWhiteSpace(lobby) || System.Text.RegularExpressions.Regex.IsMatch(lobby, @"\p{C}")) return null;
		return (id, place, lobby, query["ticket"]!);
	}

	public static bool IsJoinTicket(string? value) => value is { Length: 69 } &&
		System.Text.RegularExpressions.Regex.IsMatch(value, @"\Agsbj_[a-f0-9]{64}\z");

	internal static bool ValidJoin(string? ticket, string? address, int port) =>
		IsJoinTicket(ticket) && port is > 0 and <= 65535 && address != null &&
		System.Text.RegularExpressions.Regex.IsMatch(address, @"\A[A-Za-z0-9]([A-Za-z0-9.\-]{0,251}[A-Za-z0-9])?\z");

	public override void _Notification(int what)
	{
		GodotNotification?.Invoke(what);
		if (what == NotificationWMCloseRequest)
		{
			Quit();
		}
		base._Notification(what);
	}

	public Task WaitAsync(float time, CancellationToken cancellationToken = default)
	{
		ulong start = Time.GetTicksUsec();
		ulong target = start + (ulong)(time * 1_000_000.0);
		if (target <= start)
			return cancellationToken.IsCancellationRequested ? Task.FromCanceled(cancellationToken) : Task.CompletedTask;

		ScheduledWait waiter = new();
		if (cancellationToken.CanBeCanceled)
		{
			waiter.CancellationRegistration = cancellationToken.Register(
				static state => ((ScheduledWait)state!).TrySetCanceled(), waiter);
		}
		_waitQueue.Enqueue(waiter, (target, _nextWaitOrder++));
		if (!_processingWaits)
			_ = ProcessWaits();

		return waiter.Task;
	}

	private async Task ProcessWaits()
	{
		_processingWaits = true;
		try
		{
			while (_waitQueue.Count > 0)
			{
				await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

				while (_waitQueue.TryPeek(out ScheduledWait? waiter, out var priority) &&
					(waiter.Task.IsCompleted || priority.Target <= Time.GetTicksUsec()))
				{
					_waitQueue.Dequeue();
					waiter.CancellationRegistration.Dispose();
					waiter.TrySetResult(true);
				}
			}
		}
		catch (Exception ex)
		{
			while (_waitQueue.TryDequeue(out ScheduledWait? waiter, out _))
			{
				waiter.CancellationRegistration.Dispose();
				waiter.TrySetException(ex);
			}
			GSB.PrintErr("Failed to process scheduled waits: ", ex);
		}
		finally
		{
			_processingWaits = false;
		}
	}

	private sealed class ScheduledWait : TaskCompletionSource<bool>
	{
		public CancellationTokenRegistration CancellationRegistration;
	}

	public async Task WaitFrame()
	{
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	public async Task WaitPhysicsFrame()
	{
		await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
	}

	public static Task<T> RunInBackground<T>(Func<T> work)
	{
		return Task.Run(() =>
		{
			Interlocked.Increment(ref _backgroundTasks);
			try
			{
				if (_isExiting) throw new OperationCanceledException();
				return work();
			}
			finally
			{
				Interlocked.Decrement(ref _backgroundTasks);
			}
		});
	}

	public async void Quit(bool force = false, int code = 0)
	{
#if CREATOR
		// Request confirmation from interface
		if (CreatorService.Interface != null && !force)
		{
			if (!await CreatorService.Interface.OnQuitRequested()) return;
		}
#endif

		RuntimeExtensions.Shutdown();

		// Starts quit the app
		_isExiting = true;
		await AppCloseDimmer.Show();

		try
		{
			BeforeQuit?.Invoke();
		}
		catch (Exception ex)
		{
			GSB.PrintWarn("Error present when quitting: ", ex);
		}
		Callable.From(() =>
		{
			CurrentAppEntryNode?.QueueFree();
			Callable.From(() =>
			{
				long deadline = System.Environment.TickCount64 + 3000;
			while (Volatile.Read(ref _backgroundTasks) > 0 && System.Environment.TickCount64 < deadline)
			{
				Thread.Sleep(1);
			}
			KillAllChildProcesses();
			GetTree().Quit(code);
			System.Environment.Exit(0);
			}).CallDeferred();
		}).CallDeferred();
	}

	public enum AppEntryEnum
	{
		Client,
		Creator,
		MobileUI,
		Renderer,
		Launcher,
		HostLauncher
	}

	public Node SwitchEntry(AppEntryEnum appEntry)
	{
		GSB.Print("Switching entry to: ", appEntry);
		CurrentAppEntryNode?.QueueFree();
		CurrentAppEntry = appEntry;
		Node node = LoadEntry(appEntry);
		CurrentAppEntryNode = node;
		GetNode("/root/").AddChild(node);
		return node;
	}

	public static Node LoadEntry(AppEntryEnum appEntry)
	{
		string sceneToLoad = appEntry switch
		{
			AppEntryEnum.Client => "res://scenes/client/client.tscn",
			AppEntryEnum.Creator => "res://scenes/creator/creator.tscn",
			AppEntryEnum.MobileUI => "res://scenes/mobile/mobile.tscn",
			AppEntryEnum.Renderer => "res://scenes/renderer/renderer.tscn",
			AppEntryEnum.Launcher => "res://scenes/launcher/launcher.tscn",
			AppEntryEnum.HostLauncher => "res://scenes/hostlauncher/hostlauncher.tscn",
			_ => "res://scenes/client/client.tscn",
		};
		string? iconToLoad = appEntry switch
		{
			AppEntryEnum.Client => "client",
			AppEntryEnum.Creator => "creator",
			_ => null
		};

		// Set app icon
		if (iconToLoad != null)
		{
			string platform = "windows";

			if (OS.HasFeature("macos"))
			{
				platform = "mac";
			}

			if (OS.HasFeature("linux"))
			{
				platform = "linux";
			}

			string iconPath = $"res://assets/textures/logo/{iconToLoad}/{platform}.png";
			DisplayServer.SetIcon(GD.Load<Image>(iconPath));
		}

		GSB.Print(appEntry, ": Loading Entry scene");
		Node node = CreateInstanceFromScene<Node>(sceneToLoad);
		return node;
	}

	private static IntPtr DllImportResolver(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
	{
		if (!IsInGDEditor)
		{
			return IntPtr.Zero;
		}

		if (IsMobileBuild)
		{
			// Use the mobile default resolver
			return IntPtr.Zero;
		}

		string platform = ResolveCurrentPlatform();
		bool siliconMac = (OS.HasFeature("macos") && OS.HasFeature("arm64")); // development is supported on mac silicon

		if (!OS.HasFeature("x86_64") && !siliconMac)
		{
			if (IsInGDEditor)
			{
				GSB.PrintWarn("Unsupported platform for development");
			}

			// i wasted an hour finding this damn return statement... -jeweleyed
			if (platform == "android" || platform == "ios")
			{
				return IntPtr.Zero;
			}
		}

		string? dllPath = ResolveDllPath(libraryName, platform);

		if (dllPath == null)
		{
			return IntPtr.Zero;
		}

		return NativeLibrary.Load(dllPath, assembly, searchPath);
	}

	internal static string ResolveCurrentPlatform()
	{
		string platform;

		if (OS.HasFeature("windows"))
		{
			platform = "windows";
		}
		else if (OS.HasFeature("macos"))
		{
			platform = "macos";
		}
		else if (OS.HasFeature("android"))
		{
			platform = "android";
		}
		else
		{
			platform = "linux";
		}

		return platform;
	}

	internal static string? ResolveDllPath(string libraryName, string platform)
	{
		Dictionary<string, string> platformExtensions = new()
		{
			["windows"] = "dll",
			["macos"] = "dylib",
			["linux"] = "so"
		};

		Dictionary<string, string> libraryPaths = new()
		{
			["discord_game_sdk"] = "native/discord",
			["Luau.Compiler"] = "native/Luau.Compiler",
			["Luau.VM"] = "native/Luau.VM",
		};

		if (!libraryPaths.TryGetValue(libraryName, out string? pathb))
		{
			return null;
		}

		if (!IsInGDEditor)
		{
			return $"{libraryName}.{platformExtensions[platform]}";
		}

		if (IsServerBuild)
		{
			return $"native/{platform}/{libraryName}.{platformExtensions[platform]}";
		}
		else
		{
			return $"{pathb}/{platform}/{libraryName}.{platformExtensions[platform]}";
		}
	}

	// Workaround for instance create
	public static T CreateInstanceFromScene<T>(string path) where T : Node
	{
		if (CachedScenes.ContainsKey(path) == false)
		{
			CachedScenes[path] = ResourceLoader.Load<PackedScene>(path, null, ResourceLoader.CacheMode.IgnoreDeep);
		}
		return CachedScenes[path].Instantiate<T>();
	}

	/// <summary>
	/// Checks if a byte array appears to be Zstd-compressed (vs plain JSON).
	/// Delegates to ZstdCompressionUtils.IsZstdCompressed.
	/// </summary>
	public static bool IsZstdCompressed(byte[] data)
	{
		return GoScriptBuild.Utils.Compression.ZstdCompressionUtils.IsZstdCompressed(data);
	}

	[JsonSerializable(typeof(string))]
	[JsonSerializable(typeof(bool))]
	[JsonSerializable(typeof(int))]
	[JsonSerializable(typeof(object))]
	internal partial class GenericJsonContext : JsonSerializerContext { }
}

public class MissingComponentException(string msg) : Exception(msg) { }
