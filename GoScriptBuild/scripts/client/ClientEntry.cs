// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#if CREATOR || DEBUG || GSB_DOCKER || GSB_LAN_HOST
#define ALLOW_SELFHOST
#endif

using Godot;
using GoScriptBuild.Client.Debugger;
using GoScriptBuild.Client.Settings;
using GoScriptBuild.Client.Settings.Appliers;
using GoScriptBuild.Client.WebAPI;
using GoScriptBuild.Shared.Settings;
#if CREATOR
using GoScriptBuild.Creator.Utils;
#endif
using GoScriptBuild.Datamodel;
using GoScriptBuild.Datamodel.Services;
using GoScriptBuild.Networking;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using GoScriptBuild.Shared.AssetLoaders;

namespace GoScriptBuild.Client;

public sealed partial class ClientEntry : Node3D
{
	private const int StatusPollIntervalSec = 2;
	private const string LocalTestLogPath = "user://logs/localtest";
	public event Action? NetworkEssentialsReady;
	public event Action? LeaveGameRequested;
	public event Action? TargetServerReady;
	public NetworkService NetworkService { get; private set; } = null!;
	public DatamodelBridge DatamodelBridge { get; private set; } = null!;

	public World Root = null!;
	public bool IsFocused = false;
	public bool IsContained = false;
	public bool IsNetEssentialsReady { get; private set; } = false;
	private readonly List<int> _clientProcesses = [];
	public bool IsSoloTest = false;
	public bool IsLanSession { get; private set; }
	public bool IsServerAccountSession { get; private set; }

	public int TestUserID = 1144;
	/// <summary>GSB: leave a game that asks for a login instead of showing the question.</summary>
	public bool GuestOnly { get; private set; }
	public int TestClientCount = 0;
	public bool TestModeReady = false;

	private Timer? _connectTimer;
	private APIClientAuthResponseMessage? _clientConnectData;
	private System.Action<string>? _localAuthCallback;
	private System.Action<string>? _localAuthStatus;
	private Button? _localAuthOkButton;
	private ConfirmationDialog? _localAuthDialog;
	private LineEdit? _localAuthPassword;
#if CREATOR
	private string? _creatorTestToken;
#endif
#if ALLOW_SELFHOST
	public Vector3? DebugSpawnPos { get; private set; }
	public float? DebugSpawnRot { get; private set; }
#endif

	private string? _debugAddress;
	private int? _debugPort;

	internal DebugAgent? DebugAgent { get; private set; }

	public ClientEntry()
	{
		Root = Globals.LoadInstance<World>();
	}

	public async void Entry(ClientEntryData? data = null)
	{
		// Wait process frame for scene to be ready
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

		Stopwatch sw = new();
		sw.Start();
		Dictionary<string, string> cmdargs = Globals.ReadCmdArgs();
		cmdargs.TryGetValue("server-directory-url", out string? serverDirectoryUrl);
		LanServerDiscoveryHost.ConfigurePublicDirectoryEndpoint(serverDirectoryUrl);

		bool isClient = false;
		bool isServer = false;
		bool isSubWorld = cmdargs.ContainsKey("subworld");

		cmdargs.TryGetValue("network", out string? networkMode);
		bool hosted = OS.HasEnvironment("GSB_SERVER_ID") && OS.HasEnvironment("GSB_PLACE_ID");
		if (hosted) networkMode = "server";
		cmdargs.TryGetValue("entry", out string? pathEntry);
		cmdargs.TryGetValue("token", out string? token);
		// Website sessions are never game-server credentials.
		GoScriptBuild.Client.WebAPI.SiteAccount.Load();

		// Handle goscriptbuild:// deeplink (join/edit)
		cmdargs.TryGetValue("deeplink", out string? deeplinkUri);
		string? joinTicket = data?.JoinTicket;
		string? deeplinkAddress = joinTicket == null ? null : data?.ConnectAddress;
		int deeplinkPort = data?.ConnectPort ?? 0;
		int deeplinkPlaceId = data?.PlaceId ?? 0;
		if (data == null && deeplinkUri != null)
		{
			var parsed = Globals.ParseDeeplink(deeplinkUri);
			if (parsed is not { Action: "join" } join)
			{
				GD.PushError("Invalid join link. Use Play on the website to get a new ticket.");
				Globals.Singleton.Quit(true);
				return;
			}
			joinTicket = join.Ticket;
			deeplinkAddress = join.Address;
			deeplinkPort = join.Port;
			deeplinkPlaceId = (int)join.PlaceId;
		}
		cmdargs.TryGetValue("debug", out string? debugAddress);
		cmdargs.TryGetValue("debug-id", out string? debugID);
#if ALLOW_SELFHOST
		cmdargs.TryGetValue("address", out string? connectAddress);
		cmdargs.TryGetValue("world", out string? worldPath);
		cmdargs.TryGetValue("place-id", out string? sitePlaceIdStr);
		if (cmdargs.TryGetValue("updates", out string? updatesFolder) && updatesFolder.Length > 0 && cmdargs.ContainsKey("lan-dedicated") && !string.IsNullOrWhiteSpace(worldPath))
			worldPath = GoScriptBuild.Hosting.ServerUpdater.Choose(updatesFolder, worldPath); // GSB: the newest version this server fetched
		cmdargs.TryGetValue("port", out string? portStr);
		cmdargs.TryGetValue("id", out string? testUserID);
		cmdargs.TryGetValue("solo", out string? soloPath);
		cmdargs.TryGetValue("nplr", out string? nPlrStr);
		cmdargs.TryGetValue("spawnpos", out string? spawnPosStr);
		cmdargs.TryGetValue("spawnrot", out string? spawnRotStr);
		cmdargs.TryGetValue("ctoken", out string? ctoken); // Creator test token
		cmdargs.TryGetValue("server-auth-url", out string? serverAuthUrl);
		cmdargs.TryGetValue("server-auth-secret", out string? serverAuthSecret);
		cmdargs.TryGetValue("maxplayers", out string? maxPlayersStr);
		cmdargs.TryGetValue("banfile", out string? banFilePath);
		cmdargs.TryGetValue("local-accounts", out string? localAccountsStr);
		cmdargs.TryGetValue("datadir", out string? dataDir);
		cmdargs.TryGetValue("lan-name", out string? lanName);
		cmdargs.TryGetValue("lan-genre", out string? lanGenre);
		bool lanHost = cmdargs.ContainsKey("lan-host");
		bool lanDedicated = cmdargs.ContainsKey("lan-dedicated");
		bool lanDashboard = cmdargs.ContainsKey("lan-dashboard"); // LAUNCHER-ADD
					cmdargs.TryGetValue("lan-join", out string? lanJoinAddress);
			// A local test child (Creator's Play button) talks only to the server on this machine.
			bool isLocalTestChild = cmdargs.ContainsKey("ltchild");

		connectAddress ??= "127.0.0.1";
		portStr ??= "24221";
		if (deeplinkAddress != null)
		{
			connectAddress = deeplinkAddress;
			portStr = deeplinkPort.ToString();
			lanJoinAddress = deeplinkAddress; // reuse the direct-connect path (no site-hosted world)
		}
		if (data is { WifiGuest: true, ConnectAddress: { } wifiAddress })
		{
			// GSB: the phone app's "Play on this Wi-Fi": a plain LAN join
			lanJoinAddress = wifiAddress;
			GuestOnly = true;
		}
		nPlrStr ??= "1";

#if GSB_DOCKER
		portStr = "7777";
#endif

		int port = portStr.ToInt();
		int nPlr = nPlrStr.ToInt();
		if ((lanHost || lanDedicated) && lanJoinAddress != null)
		{
			GD.PushError("Choose either -lan-host or -lan-join ADDRESS, not both.");
			Globals.Singleton.Quit(true);
			return;
		}
		if (lanJoinAddress != null)
		{
			if (string.IsNullOrWhiteSpace(lanJoinAddress))
			{
				GD.PushError("-lan-join requires an IP address or hostname.");
				Globals.Singleton.Quit(true);
				return;
			}
			connectAddress = lanJoinAddress;
		}
		if ((lanHost || lanDedicated) && string.IsNullOrWhiteSpace(worldPath))
		{
			GD.PushError("A LAN host requires -world PATH_TO_WORLD.");
			Globals.Singleton.Quit(true);
			return;
		}
		IsLanSession = lanHost || lanDedicated || lanJoinAddress != null;

		if (testUserID != null)
		{
			TestUserID = int.Parse(testUserID);
		}
#endif

#if CREATOR
		_creatorTestToken = ctoken;

		if (!string.IsNullOrWhiteSpace(_creatorTestToken))
		{
			GoScriptBuildCreatorAPI.SetToken(_creatorTestToken);
		}
#endif
		networkMode ??= "client";

		if (networkMode == "server")
		{
			isServer = true;
		}
		else
		{
			isClient = true;
		}
		if (lanHost || lanDedicated)
		{
			isServer = true;
			isClient = false;
		}
		else if (lanJoinAddress != null)
		{
			isServer = false;
			isClient = true;
		}

		if (data != null)
		{
			isClient = !data.Value.TestIsServer ?? true;
			isServer = data.Value.TestIsServer ?? false;
#if ALLOW_SELFHOST
			worldPath = data.Value.TestWorldPath;
			TestUserID = data.Value.TestUserID ?? 1144;
			debugID = data.Value.TestDebugID ?? debugID;
			port = data.Value.ConnectPort ?? port;

			if (data.Value.ConnectAddress != null)
			{
				connectAddress = data.Value.ConnectAddress;
			}
#endif
		}

		if (!IsContained)
		{
			IsFocused = true;
		}

#if ALLOW_SELFHOST
		// Debug spawn position and rotation
		if (spawnPosStr != null)
		{
			string[] splited = spawnPosStr.TrimStart('v').Split(',');
			DebugSpawnPos = new(int.Parse(splited[0]), int.Parse(splited[1]), int.Parse(splited[2]));
		}
		if (spawnRotStr != null)
		{
			string splited = spawnRotStr.TrimStart('v');
			DebugSpawnRot = float.Parse(splited);
		}

		// If localtest, spawn instance
		if (soloPath != null)
		{
			isClient = false;
			isServer = true;
			IsSoloTest = true;
			worldPath = soloPath;
		}
#endif

		if (debugAddress != null)
		{
			DebugAgent = new();
			sw.Restart();
			GSB.Print($"Connecting to debug server {debugAddress}");
			string[] segments = debugAddress.Split(':');
			try
			{
				_debugAddress = segments[0];
				_debugPort = int.Parse(segments[1]);
				await DebugAgent.Start(_debugAddress, _debugPort.Value, debugID);
			}
			catch (Exception ex)
			{
				GD.PushError(ex);
				Globals.Singleton.Quit(true);
			}
			GSB.Print($"Debug server connected in {sw.ElapsedMilliseconds}ms");
		}

		// Set landscape for mobile
		if (Globals.IsMobileBuild)
		{
			DisplayServer.ScreenSetOrientation(DisplayServer.ScreenOrientation.Landscape);
			DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
		}

		// Setup essentials
		ClientSettingsService settings = new()
		{
			Name = "ClientSettings",
			Entry = this
		};
		AddChild(settings, true, InternalMode.Front);

		// Use init flow in case it can be stopped by Rendering device switcher
		settings.Init();
		if (!Globals.IsHeadless) GoScriptBuild.Viewing.ViewerContentSite.Start(settings); // GSB: blood and gore by the account

		AssetLoader.Singleton.MaxConcurrentRequests = ClientSettingsService.Instance.Get<int>(SharedSettingKeys.Advanced.AssetQueue);

		settings.AddChild(new DisplaySettingsApplier { Name = "DisplaySettingsApplier" }, true, InternalMode.Front);
		settings.AddChild(new AudioSettingsApplier { Name = "AudioSettingsApplier" }, true, InternalMode.Front);
		settings.AddChild(new GraphicsSettingsApplier { Name = GraphicsSettingsApplier.NodeName, Settings = settings }, true, InternalMode.Front);

		DatamodelBridge = new()
		{
			Name = "DatamodelBridge"
		};
		AddChild(DatamodelBridge, true);

		NetworkService networkService = new()
		{
			Name = "NetworkService",
			Entry = this
		};
		NetworkService = networkService;

		networkService.Attach(Root);
		networkService.IsServer = isServer;
		networkService.NetworkParent = Root;
		if (maxPlayersStr != null && int.TryParse(maxPlayersStr, out int parsedMaxPlayers) && parsedMaxPlayers > 0)
		{
			networkService.MaxPlayers = parsedMaxPlayers;
		}
		if (!string.IsNullOrWhiteSpace(lanName))
		{
			networkService.ServerName = lanName!;
		}
		if (!string.IsNullOrWhiteSpace(lanGenre))
		{
			networkService.ServerGenre = lanGenre!;
		}
		if (!string.IsNullOrWhiteSpace(banFilePath))
		{
			networkService.BanFilePath = banFilePath!;
		}
		if (localAccountsStr != null)
		{
			networkService.LocalAccountMode = true;
		}
		if (!string.IsNullOrWhiteSpace(dataDir))
		{
			networkService.ServerDataDir = dataDir!;
		}
#if ALLOW_SELFHOST
		if (isServer)
		{
			networkService.ServerAccountEndpoint = serverAuthUrl?.Trim() ?? string.Empty;
			networkService.ServerAccountSecret = serverAuthSecret ?? string.Empty;
		}
#endif

		AddChild(Root.GDNode, true);
		Root.Root = Root;
		Root.Entry = this;
		Root.World3D = GetWorld3D();
		Root.InitEntry();

		DatamodelBridge.Attach(Root);
		World.Current = Root;

		GSB.Print("World current setup!");
		IsNetEssentialsReady = true;
		NetworkEssentialsReady?.Invoke();

		sw.Restart();
		Root.Setup();
		GSB.Print($"World setup in {sw.ElapsedMilliseconds}ms");

#if ALLOW_SELFHOST
		// Load the test world for server
		if (isServer)
		{
			if (string.IsNullOrWhiteSpace(pathEntry))
			{
				// null out path entry if null
				pathEntry = null;
			}
			FreeLook freeLook = new() { Name = "FreeLook" };
			Root.GDNode.AddChild(freeLook, false, @internal: Node.InternalMode.Back);

			freeLook.GlobalPosition = new(0, 2, -4);
			freeLook.RotationDegrees = new(-25, 180, 0);

			sw.Restart();

			if (worldPath != null)
			{
				worldPath = ProjectSettings.GlobalizePath(worldPath);
				GSB.Print("Loading world with entry: ", pathEntry);
				try
				{
					await DatamodelLoader.LoadWorldFile(Root, worldPath, pathEntry);
				}
				catch (Exception ex)
				{
					GSB.PrintErr(ex);
					OS.Alert("World load failed");
					Globals.Singleton.Quit();
					return;
				}
				GSB.Print("World Loaded!");
			}
			Root.Environment.CameraOverride = freeLook;

			GSB.Print($"World loaded in {sw.ElapsedMilliseconds}ms");
			GoScriptBuild.Diagnostics.PerfReport.MaybeStart(Root);
			GoScriptBuild.Diagnostics.SlowSteps.Start();
		}

		if (IsSoloTest && !isSubWorld)
		{
			for (int i = 1; i <= nPlr; i++)
			{
				LocalTestStartClient(port);
			}
			TestModeReady = true;

			Globals.BeforeQuit += () =>
			{
				foreach (int pid in _clientProcesses)
				{
					if (OS.IsProcessRunning(pid))
					{
						OS.Kill(pid);
					}
				}
			};
		}
#endif

		GSB.Print("World setup!");
		if (hosted)
		{
			try { await StartHosted(); }
			catch (Exception e)
			{
				GD.PushError("GoScriptBuild hosted session failed: " + e.GetType().Name);
				GetTree().Quit(1);
			}
			return;
		}

		if (OS.HasFeature("lowfps"))
		{
			Engine.MaxFps = 15;
		}
		else if (OS.HasFeature("potatofps"))
		{
			// Activate Potato Mode
			Engine.MaxFps = 2;
		}

		if (isServer)
		{
			GoScriptBuild.Pacing.ServerPace.Apply(); // GSB: a server without a window runs at the hosted servers' frame rate
			// A solo Creator test never talks to the website: the world is on this disk and
			// a saved sign-in must not turn it into a production server.
			if (token != null && !IsLanSession && !IsSoloTest)
			{
				networkService.IsProd = true;
				networkService.StopWhenEmpty = true;
				GSB.Print("Server Authenticating...");
				GoScriptBuildAuthAPI.SetAuthToken(token);
				GoScriptBuildServerAPI.SetAuthToken(token);
				Engine.MaxFps = 30;
				try
				{
					Stopwatch sw2 = new();
					sw2.Start();
					GSB.Print("Sending listen...");
					APIServerListenResponse listenRes = await GoScriptBuildAuthAPI.SendServerListen();

					GSB.Print("GoScriptBuild Server Info ----");
					GSB.Print("Server ID: ", listenRes.ServerID);
					GSB.Print("World ID: ", listenRes.WorldID);
					GSB.Print("Port: ", listenRes.Port);
					GSB.Print("Started at: ", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ"));
					GSB.Print("--------------------------");
					Root.WorldID = listenRes.WorldID;
					Root.ServerID = listenRes.ServerID;

					GSB.Print("Listen sent ", sw2.ElapsedMilliseconds, "ms");

					GSB.Print("Downloading world...");

					sw2.Restart();
					byte[] worldContent = await GoScriptBuildServerAPI.DownloadWorld(listenRes.WorldID);
					GSB.Print("World downloaded in ", sw2.ElapsedMilliseconds, "ms");
					sw2.Restart();
					GSB.Print("Constructing...");
					await DatamodelLoader.LoadWorldBytes(Root, worldContent, listenRes.PlacePath);
					GSB.Print("Construction finishes in ", sw2.ElapsedMilliseconds, "ms");

					int fport = listenRes.Port;

#if GSB_DOCKER
					// Override port on docker
					fport = 7777;
#endif

					networkService.CreateServer(fport);
				}
				catch (Exception ex)
				{
					// Error bruh
					GSB.PrintErr(ex.ToString());
					Globals.Singleton.Quit();
				}
			}
			else
			{
#if ALLOW_SELFHOST
				try
				{
					// Start local server
					if (sitePlaceIdStr != null)
					{
						if (!int.TryParse(sitePlaceIdStr, out int sitePlaceId) || sitePlaceId <= 0)
							throw new ArgumentException("-place-id must be a positive website listing ID.");
						if (networkService.LocalAccountMode || !string.IsNullOrEmpty(networkService.ServerAccountEndpoint))
							throw new InvalidOperationException("Listed servers require website join tickets, not server-local accounts.");
						// GSB: a server key speaks for one world only, so a rented machine needs no sign-in.
						string? ownerToken = GameServerCredentials.ReadServerKey(System.Environment.GetEnvironmentVariable("GSB_SERVER_KEY")) ?? System.Environment.GetEnvironmentVariable("GSB_SITE_TOKEN") ?? token ?? SiteAccount.Token;
						if (string.IsNullOrWhiteSpace(ownerToken))
							throw new InvalidOperationException("A published server requires a server key (GSB_SERVER_KEY) or its owner's sign-in.");
						Root.WorldID = sitePlaceId;
						GoScriptBuild.Utils.GoScriptBuildAPI.SetAuthToken(ownerToken);
						// Achievements, purchase checks, friends, chat log and datastores speak for this world.
						GameServerCredentials.UseListed(sitePlaceId, ownerToken);
						networkService.IsProd = true;
					}
					GSB.Print("Starting local server on " + port);
					networkService.CreateServer(port);
					GoScriptBuild.Hosting.ServerStop.Watch(networkService); // GSB: saves progress when the machine stops the server
					GoScriptBuild.Hosting.ServerUpdater.Start(networkService); // GSB: the Creator's Update server button
					if (cmdargs.ContainsKey("upnp")) GoScriptBuild.Hosting.RouterPort.Open(this, port); // GSB: router port while the server runs
					if (lanHost)
					{
						LocalTestStartClient(port, true);
						TestModeReady = true;
					}
					if (DebugAgent != null)
						await DebugAgent.SendServerReady();
					if (lanDashboard) // LAUNCHER-ADD
					{
						UI.ServerDashboard dashboard = new();
						AddChild(dashboard);
						dashboard.Open();
					}
				}
				catch (Exception ex)
				{
					GD.PushError(ex);
					OS.Alert("Local host start failure");
					Globals.Singleton.Quit(true);
				}
#endif
			}
		}

		if (isClient)
		{
			// Local test children and solo tests connect straight to 127.0.0.1. Only a real
			// website join spends a token on the site handshake.
			if (token != null && !IsLanSession && !IsSoloTest && !isLocalTestChild)
			{
				GSB.Print("Connecting to GoScriptBuild...");
				// Request auth to server
				GoScriptBuildAuthAPI.SetAuthToken(token);

				try
				{
					_clientConnectData = await GoScriptBuildAuthAPI.SendClientConnect();

					GSB.Print("GoScriptBuild Network Info ----");
					GSB.Print("World ID: ", _clientConnectData.Value.WorldID);
					GSB.Print("Server ID: ", _clientConnectData.Value.ServerID);
					GSB.Print("Connected at: ", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ"));
					GSB.Print("--------------------------");

					Root.WorldID = _clientConnectData.Value.WorldID;
					Root.ServerID = _clientConnectData.Value.ServerID;
					networkService.IsProd = true;

					_connectTimer = new() { OneShot = true };
					AddChild(_connectTimer);
					_connectTimer.Timeout += PollServerStatus;
					PollServerStatus();
				}
				catch (Exception ex)
				{
					GSB.PrintErr(ex);
					networkService.DisconnectSelf(ex.Message, NetworkService.DisconnectionCodeEnum.ConnectionFailure);
				}
			}
#if ALLOW_SELFHOST
			else if (IsLanSession)
			{
				// A website join names its world. The ticket only works on a server for that
				// world, so the title, icon, achievements and game.GameID can use it.
				if (joinTicket != null && deeplinkPlaceId > 0) Root.WorldID = deeplinkPlaceId;
				networkService.JoinTicket = joinTicket;
				if (joinTicket != null && deeplinkPlaceId > 0) GoScriptBuild.Hosting.ListedJoin.ConnectNearby(connectAddress, port, deeplinkPlaceId, 
					(a, certificate) => { networkService.ServerCertificate = certificate; networkService.CreateClient(a, port); },
					reason => networkService.DisconnectSelf(reason, NetworkService.DisconnectionCodeEnum.ConnectionFailure));
				else networkService.CreateClient(connectAddress, port);
			}
			else
			{
				// Local testing
				networkService.CreateClient(connectAddress, port);
			}
#endif
		}
	}

	// A server the website's hosting started (GSB_SERVER_ID / GSB_PLACE_ID). It downloads the
	// world, listens on GSB_SERVER_PORT (default 24221) like any other server, reports to the
	// website every minute and stops after 5 minutes without players or on SIGTERM.
	private async Task StartHosted()
	{
		var clock = Stopwatch.StartNew();
		string id = OS.GetEnvironment("GSB_SERVER_ID");
		string place = OS.GetEnvironment("GSB_PLACE_ID");
		if (!Guid.TryParseExact(id,"D",out _) || !int.TryParse(place,out int world) || world <= 0) throw new ArgumentException();
		int port = int.TryParse(OS.GetEnvironment("GSB_SERVER_PORT"), out int p) && p is > 0 and <= 65535 ? p : 24221;
		Root.WorldID = world;
		var net = Root.Network;
		net.IsProd = true;
		net.IsHostedServer = true;
		using System.Net.Http.HttpClient http = new(new HttpClientHandler { AllowAutoRedirect=false }) { Timeout=TimeSpan.FromSeconds(20) };
		Engine.MaxFps = 30;
		GameServerCredentials.UseHosted(Guid.ParseExact(id,"D"),OS.GetEnvironment("GSB_SERVER_SECRET"));
		http.BaseAddress = new Uri(OS.GetEnvironment("GSB_API_BASE_URL").TrimEnd('/')+"/api/servers/");
		if (http.BaseAddress.Scheme != "https" && !http.BaseAddress.IsLoopback) throw new ArgumentException();
		http.DefaultRequestHeaders.Authorization = new("Bearer",OS.GetEnvironment("GSB_SERVER_SECRET"));
		using (var response = await http.GetAsync(id+"/bundle"))
		{
			response.EnsureSuccessStatusCode();
			using var gzip = new System.IO.Compression.GZipStream(await response.Content.ReadAsStreamAsync(),System.IO.Compression.CompressionMode.Decompress);
			using var packed = new System.IO.MemoryStream();
			byte[] buffer = new byte[65536];
			int length;
			while ((length = await gzip.ReadAsync(buffer)) > 0)
			{
				if (packed.Length+length > 96*1024*1024) throw new System.IO.InvalidDataException();
				packed.Write(buffer,0,length);
			}
			await DatamodelLoader.LoadWorldBytes(Root,packed.ToArray());
		}
		net.CreateServer(port);
		long last = 0, occupied = clock.ElapsedMilliseconds/1000;
		bool registered = false;
		var shutdown = new System.Threading.CancellationTokenSource();
		using var signal = OperatingSystem.IsLinux() ? System.Runtime.InteropServices.PosixSignalRegistration.Create(
			System.Runtime.InteropServices.PosixSignal.SIGTERM, context => { context.Cancel=true; shutdown.Cancel(); }) : null;
		while (true)
		{
			long seconds = clock.ElapsedMilliseconds/1000;
			int count = Root.Players.AbsolutePlayersCount;
			if (count>0) occupied=seconds;
			bool stop = seconds-occupied>=300 || shutdown.IsCancellationRequested;
			if (stop)
				await GoScriptBuild.Providers.Datastore.GSBDatastoreProvider.FlushHosted().WaitAsync(TimeSpan.FromSeconds(5));
			if (!registered || seconds-last>=60 || stop)
			{
				int delta = (int)Math.Min(seconds-last,60);
				var beat = new System.Text.Json.Nodes.JsonObject {
					["serverId"]=id,["playerCount"]=count,["heartbeatId"]=Guid.NewGuid().ToString(),
					["activeSecondsDelta"]=delta,["stopping"]=stop && seconds-last<=60 };
				using var result = await http.PostAsync("heartbeat",new StringContent(beat.ToJsonString(),Encoding.UTF8,"application/json"));
				result.EnsureSuccessStatusCode();
				last+=delta;
				registered=true;
				continue;
			}
			if (stop) break;
			await Task.Delay(1000);
		}
		GetTree().Quit(0);
	}

	private async void PollServerStatus()
	{
		Timer? timer = _connectTimer;
		if (timer == null || !_clientConnectData.HasValue) return;

		try
		{
			APIServerStatus status = await GoScriptBuildAuthAPI.CheckServerStatus();

			GSB.Print(status.Status);
			if (status.Status == "started")
			{
				timer.Timeout -= PollServerStatus;
				timer.QueueFree();
				_connectTimer = null;
				TargetServerReady?.Invoke();
				NetworkService.CreateClient(_clientConnectData.Value.IP, _clientConnectData.Value.Port);
			}
		}
		catch (Exception ex)
		{
			GD.PushError(ex);
		}
		finally
		{
			if (_connectTimer == timer && GodotObject.IsInstanceValid(timer))
			{
				timer.Start(StatusPollIntervalSec);
			}
		}
	}

	/// <summary>goscriptbuild.com sign-in. Calls <paramref name="done"/> after sign-in OR when the player chooses to play as a guest.</summary>
	internal void PromptSiteLogin(Action done)
	{
		ConfirmationDialog dlg = new() { Title = "Sign in to Go.Script.Build()" };
		dlg.Set("hide_on_ok", false);
		VBoxContainer box = new();
		box.AddChild(new Label { Text = "Use your goscriptbuild.com account. Your password is sent only to goscriptbuild.com, never to the server." });
		LineEdit user = new() { PlaceholderText = "Username", MaxLength = 24 };
		LineEdit pass = new() { PlaceholderText = "Password", Secret = true };
		LineEdit totp = new() { PlaceholderText = "2FA code (if enabled)", MaxLength = 6, Visible = false };
		Label status = new() { AutowrapMode = TextServer.AutowrapMode.Word };
		Button guest = new() { Text = "Play as guest" };
		Button browser = new() { Text = "Sign in with browser…", TooltipText = "Approve this sign-in on goscriptbuild.com using your existing session" };
		box.AddChild(user); box.AddChild(pass); box.AddChild(totp); box.AddChild(status); box.AddChild(guest); box.AddChild(browser);
		dlg.AddChild(box);
		dlg.GetOkButton().Text = "Sign in";
		bool finished = false;
		void Finish() { if (finished) return; finished = true; dlg.QueueFree(); done(); }
		guest.Pressed += Finish;
		dlg.Canceled += Finish;
		browser.Pressed += async () =>
		{
			if (finished) return;
			bool Live() => !finished && GodotObject.IsInstanceValid(dlg) && GodotObject.IsInstanceValid(browser) && GodotObject.IsInstanceValid(status);
			browser.Disabled = true; dlg.GetOkButton().Disabled = true;
			status.Text = "Contacting goscriptbuild.com...";
			SiteAccount.DeviceAuthInfo? info = await SiteAccount.BeginDeviceSignInAsync();
			if (!Live()) return;
			if (info == null) { status.Text = "Could not start browser sign-in. Check your connection and try again."; browser.Disabled = false; dlg.GetOkButton().Disabled = false; return; }
			string url = string.IsNullOrEmpty(info.VerificationUriComplete) ? info.VerificationUri : info.VerificationUriComplete;
			status.Text = $"Approve code {info.UserCode} in your browser to finish signing in.";
			OS.ShellOpen(url);
			DateTime deadline = DateTime.UtcNow.AddSeconds(info.ExpiresIn);
			while (DateTime.UtcNow < deadline && Live())
			{
				await Task.Delay(info.Interval * 1000);
				if (!Live()) return;
				SiteAccount.DevicePollResult result = await SiteAccount.PollDeviceSignInAsync(info);
				if (!Live()) return;
				switch (result.Status)
				{
					case SiteAccount.DevicePollStatus.Approved:
						SiteAccount.SetToken(result.Token!, result.Username ?? "");
						Finish();
						return;
					case SiteAccount.DevicePollStatus.Denied:
						status.Text = "Sign-in request was denied in the browser.";
						browser.Disabled = false; dlg.GetOkButton().Disabled = false;
						return;
					case SiteAccount.DevicePollStatus.Expired:
						status.Text = "That code expired. Try again.";
						browser.Disabled = false; dlg.GetOkButton().Disabled = false;
						return;
					case SiteAccount.DevicePollStatus.Error:
						status.Text = "Sign-in failed: " + (result.Error ?? "unknown error");
						browser.Disabled = false; dlg.GetOkButton().Disabled = false;
						return;
					case SiteAccount.DevicePollStatus.SlowDown:
						await Task.Delay(1000);
						break;
				}
			}
			if (Live()) { status.Text = "That code expired. Try again."; browser.Disabled = false; dlg.GetOkButton().Disabled = false; }
		};
		dlg.Confirmed += async () =>
		{
			if (string.IsNullOrWhiteSpace(user.Text) || string.IsNullOrEmpty(pass.Text)) { status.Text = "Enter your username and password."; return; }
			dlg.GetOkButton().Disabled = true; status.Text = "Signing in...";
			string? err = await GoScriptBuild.Client.WebAPI.SiteAccount.LoginAsync(user.Text.Trim(), pass.Text, string.IsNullOrWhiteSpace(totp.Text) ? null : totp.Text.Trim(),
				() => !finished && GodotObject.IsInstanceValid(dlg));
			if (finished || !GodotObject.IsInstanceValid(dlg)) return;
			dlg.GetOkButton().Disabled = false;
			if (err == null) { Finish(); return; }
			if (err == "TOTP_REQUIRED") { totp.Visible = true; status.Text = "Enter the 6-digit code from your authenticator app."; return; }
			status.Text = err;
		};
		AddChild(dlg);
		dlg.PopupCentered(new Vector2I(470, 330));
	}

	internal void PromptServerAccount(string endpoint, bool localMode, Action<string> tokenReceived)
	{
		IsServerAccountSession = true;

		if (localMode)
		{
			_localAuthCallback = tokenReceived;

			ConfirmationDialog localDialog = new() { Title = "Server Account" };
			localDialog.Set("hide_on_ok", false);
			VBoxContainer localFields = new();
			localFields.AddChild(new Label { Text = "Create an account or sign in for this server." });
			localFields.AddChild(new Label
			{
				Text = "WARNING: Do not use a password you use anywhere else. The server owner can access stored account data.",
				AutowrapMode = TextServer.AutowrapMode.Word,
				Modulate = new Color(1f, 0.6f, 0.3f)
			});
			LineEdit localUsername = new() { PlaceholderText = "Username", MaxLength = 24 };
			LineEdit localPassword = new() { PlaceholderText = "Password", Secret = true };
			CheckButton localRegister = new() { Text = "Create a new account" };
			Label localStatus = new();
			_localAuthStatus = message => localStatus.Text = message;
			localFields.AddChild(localUsername);
			localFields.AddChild(localPassword);
			localFields.AddChild(localRegister);
			localFields.AddChild(localStatus);
			localDialog.AddChild(localFields);
			localDialog.GetOkButton().Text = "Continue";
			_localAuthOkButton = localDialog.GetOkButton();
			_localAuthDialog = localDialog;
			_localAuthPassword = localPassword;
			localDialog.Confirmed += () =>
			{
				if (string.IsNullOrWhiteSpace(localUsername.Text) || string.IsNullOrEmpty(localPassword.Text))
				{
					localStatus.Text = "Enter a username and password.";
					return;
				}

				localDialog.GetOkButton().Disabled = true;
				localStatus.Text = "Contacting server...";
				NetworkService.RpcId(1, "NetLocalAuthRequest", localUsername.Text.Trim(), localPassword.Text, localRegister.ButtonPressed);
			};
			AddChild(localDialog);
			localDialog.PopupCentered(new Vector2I(470, 360));
			return;
		}

		if (!Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? authUri) || authUri.Scheme != Uri.UriSchemeHttps)
		{
			NetworkService.DisconnectSelf("This server has an invalid account endpoint. Ask the server owner to check their Network settings.", NetworkService.DisconnectionCodeEnum.AuthFailure);
			return;
		}

		ConfirmationDialog dialog = new() { Title = "Server Account" };
		dialog.Set("hide_on_ok", false);
		VBoxContainer fields = new();
		fields.AddChild(new Label { Text = "Create an account or sign in for this server." });
		LineEdit username = new() { PlaceholderText = "Username", MaxLength = 24 };
		LineEdit password = new() { PlaceholderText = "Password", Secret = true };
		CheckButton register = new() { Text = "Create a new account" };
		Label status = new();
		fields.AddChild(username);
		fields.AddChild(password);
		fields.AddChild(register);
		fields.AddChild(status);
		dialog.AddChild(fields);
		dialog.GetOkButton().Text = "Continue";
		dialog.Confirmed += async () =>
		{
			if (string.IsNullOrWhiteSpace(username.Text) || string.IsNullOrEmpty(password.Text))
			{
				status.Text = "Enter a username and password.";
				return;
			}

			dialog.GetOkButton().Disabled = true;
			status.Text = "Connecting securely...";
			try
			{
				using System.Net.Http.HttpClient client = new() { Timeout = TimeSpan.FromSeconds(90) };
				string requestJson = JsonSerializer.Serialize(new
				{
					action = register.ButtonPressed ? "register" : "login",
					username = username.Text.Trim(),
					password = password.Text
				});
				using StringContent content = new(requestJson, Encoding.UTF8, "application/json");
				using HttpResponseMessage response = await client.PostAsync(authUri, content);
				using JsonDocument document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
				JsonElement root = document.RootElement;
				if (!response.IsSuccessStatusCode || !root.TryGetProperty("ok", out JsonElement ok) || !ok.GetBoolean() ||
					!root.TryGetProperty("token", out JsonElement tokenElement) || string.IsNullOrWhiteSpace(tokenElement.GetString()))
				{
					string message = root.TryGetProperty("message", out JsonElement messageElement) ? messageElement.GetString() ?? "Login failed." : "Login failed.";
					status.Text = message;
					dialog.GetOkButton().Disabled = false;
					return;
				}

				tokenReceived(tokenElement.GetString()!);
				dialog.QueueFree();
			}
			catch (Exception ex)
			{
				status.Text = "Account service error: " + ex.Message;
				dialog.GetOkButton().Disabled = false;
			}
		};
		AddChild(dialog);
		dialog.PopupCentered(new Vector2I(460, 300));
	}

	public void OnLocalAuthSuccess(string token)
	{
		_localAuthCallback?.Invoke(token);
		_localAuthCallback = null;
		_localAuthStatus = null;
		_localAuthOkButton = null;
		_localAuthPassword = null;
		if (_localAuthDialog != null && GodotObject.IsInstanceValid(_localAuthDialog))
		{
			_localAuthDialog.QueueFree();
		}
		_localAuthDialog = null;
	}

	public void OnLocalAuthFailure(string message)
	{
		if (_localAuthOkButton != null && GodotObject.IsInstanceValid(_localAuthOkButton))
		{
			_localAuthOkButton.Disabled = false;
		}
		if (_localAuthPassword != null && GodotObject.IsInstanceValid(_localAuthPassword))
		{
			_localAuthPassword.Text = "";
			_localAuthPassword.GrabFocus();
		}
		_localAuthStatus?.Invoke(message);
	}

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (@event.IsActionPressed("toggle_fullscreen"))
		{
			ClientSettingsService.Instance.Set(SharedSettingKeys.Display.Fullscreen, !ClientSettingsService.Instance.Get<bool>(SharedSettingKeys.Display.Fullscreen));
		}
		base._UnhandledKeyInput(@event);
	}

	public override void _Process(double delta)
	{
		if ((IsSoloTest || IsLanSession) && TestModeReady)
		{
			foreach (int pid in _clientProcesses.ToArray())
			{
				if (!OS.IsProcessRunning(pid))
				{
					_clientProcesses.Remove(pid);
				}
			}

			if (_clientProcesses.Count == 0)
			{
				// Quit the process when all client close
				Globals.Singleton.Quit();
			}
		}
		base._Process(delta);
	}

	public void LeaveGame()
	{
		if (OS.HasFeature("mobile-ui"))
		{
			Globals.Singleton.SwitchEntry(Globals.AppEntryEnum.MobileUI);
		}
		else
		{
			if (!IsContained)
			{
				Globals.Singleton.Quit();
			}
			else
			{
				LeaveGameRequested?.Invoke();
			}
		}
	}

	public void LocalTestStartClient(int port = 24221, bool lanSession = false)
	{
		TestClientCount++;
		int plrID = TestClientCount;
		string exePath = OS.GetExecutablePath();

		string abs = ProjectSettings.GlobalizePath(LocalTestLogPath);

		if (!DirAccess.DirExistsAbsolute(abs))
		{
			DirAccess.MakeDirRecursiveAbsolute(abs);
		}

		string logFilePath = abs.PathJoin(plrID + ".txt");

		List<string> args = [];
		if (Globals.IsInGDEditor)
		{
			args.AddRange(["--path", ProjectSettings.GlobalizePath("res://")]);
		}
		args.AddRange(["--windowed", "--log-file", logFilePath, "-network", "client", "-id", plrID.ToString(), "-ltchild", "-port", port.ToString()]);
		args.AddRange(GoScriptBuild.Projects.LocalPackRead.ClientArgs()); // GSB: the game reads meshes from the test pack
		if (lanSession)
		{
			args.AddRange(["-lan-join", "127.0.0.1"]);
		}

#if CREATOR
		if (!string.IsNullOrWhiteSpace(_creatorTestToken))
		{
			args.AddRange(["-ctoken", _creatorTestToken]);
		}
#endif

		if (Globals.IsInGDEditor)
		{
			args.AddRange(["--remote-debug", "tcp://127.0.0.1:6007"]);
		}

		if (_debugAddress != null && _debugPort != null)
		{
			args.AddRange(["-debug", $"{_debugAddress}:{_debugPort.Value}"]);
		}

		args.AddRange("--rendering-method", RenderingDeviceSwitcher.GetCurrentDriverName());

		// Ignore rendering method switcher flag, use the same one as creator's
		args.Add("-rmswignore");

		int procID = OS.CreateProcess(exePath, [.. args]);

		_clientProcesses.Add(procID);

		GSB.Print($"Started new client process with ID {procID}");
	}

	public override void _ExitTree()
	{
		if (!Globals.IsExiting)
		{
			Root.ForceDelete();
			DatamodelBridge.Free();
		}
		base._ExitTree();
	}

	public struct ClientEntryData
	{
		public string? ConnectAddress;
		public int? ConnectPort;
		public string? JoinTicket;
		public int? PlaceId; // the website world JoinTicket is for
		public bool WifiGuest; // GSB: join a LAN game as a guest, never with an account
		public int? TestUserID;
		public bool? TestIsServer;
		public string? TestWorldPath;
		public string? TestDebugID;
	}
}
