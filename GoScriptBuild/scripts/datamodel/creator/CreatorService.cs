// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using GoScriptBuild.Creator;
using GoScriptBuild.Creator.Debugger;
using GoScriptBuild.Creator.Settings;
using GoScriptBuild.Creator.Managers;
using GoScriptBuild.Creator.UI;
using GoScriptBuild.Creator.UI.Splashes;
using GoScriptBuild.Creator.Utils;
using GoScriptBuild.Formats;
using GoScriptBuild.Scripting;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GoScriptBuild.Datamodel.Creator;

[Static("Creator"), ExplorerExclude]
public sealed partial class CreatorService : Node, IScriptObject
{
	public const string GoScriptBuildFolderName = "GoScriptBuild/";
	public const int LanHostPort = 24221;

	private long _localTestIDCounter = 0;

	[ScriptProperty] public static CreatorInterface Interface { get; private set; } = null!;
	public static CreatorClipboard Clipboard { get; private set; } = null!;

	[ScriptProperty] public static World? CurrentGame => World.Current;

	public static CreatorService Singleton { get; set; } = null!;
	public static CreatorSession? CurrentSession { get; internal set; }

	public static event Action<CreatorSession>? SessionReady;

	[ScriptProperty] public GSBSignal LocalTestStarted { get; private set; } = new();
	[ScriptProperty] public GSBSignal LocalTestStopped { get; private set; } = new();
	[ScriptProperty] public bool LocalTestActive => LocalTestProcesses.Count != 0;
	public List<int> LocalTestProcesses { get; private set; } = [];
	public List<string> LocalTestWorlds { get; private set; } = [];
	public int LocalTestPlayerCount { get; set; } = 1;
	public int LanHostMaxPlayers { get; set; } = 32;
	public string LanHostName { get; set; } = "GoScriptBuild Server";
	public string LanHostGenre { get; set; } = GoScriptBuild.Worlds.WorldGenres.Default;
	public static List<CreatorSession> Sessions { get; private set; } = [];
	public static Dictionary<string, CreatorSession> LocalTestIDToSession { get; private set; } = [];
	public static Dictionary<CreatorSession, string> SessionToLocalTestID { get; private set; } = [];

	internal DebugServer DebugServer { get; private set; } = null!;

	public CreatorService()
	{
		Singleton = this;
		Interface = new()
		{
			Service = this
		};
		Clipboard = new()
		{
			Service = this
		};
		AddChild(Interface);

		string polyFolder = Path.Join(System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments), GoScriptBuildFolderName);
		if (!Directory.Exists(polyFolder))
		{
			Directory.CreateDirectory(polyFolder);
		}
	}

	public override void _Ready()
	{
		OS.LowProcessorUsageMode = true;
		Globals.BeforeQuit += OnBeforeQuit;
		DebugServer = new();
		DebugServer.Start();

		DisplayServer.WindowSetDropFilesCallback(Callable.From<string[]>(OnFilesDropped));
		base._Ready();
	}

	public override void _ExitTree()
	{
		Globals.BeforeQuit -= OnBeforeQuit;
		base._ExitTree();
	}

	private void OnBeforeQuit()
	{
		try
		{
			StopLocalTest();
		}
		catch (Exception ex)
		{
			GSB.PrintErr("Error while quitting: ", ex);
		}
		try
		{
			CleanupSessions();
		}
		catch (Exception ex)
		{
			GSB.PrintErr("Error while quitting: ", ex);
		}
	}

	private async void OnFilesDropped(string[] files)
	{
		string firstFile = files[0];
		string firstFileExt = firstFile.GetExtension();

		if (firstFileExt == "ptmd")
		{
			Interface.ImportModel(firstFile);
		}
		else if (firstFileExt == "gsbproj")
		{
			await CreateNewSession(firstFile);
		}
		else if (firstFileExt == "gsb")
		{
			Interface.OpenWorldFile(firstFile);
		}
	}

	public override void _Process(double delta)
	{
		if (LocalTestActive)
		{
			foreach (int procID in LocalTestProcesses.ToArray())
			{
				if (!OS.IsProcessRunning(procID))
				{
					LocalTestProcesses.Remove(procID);
				}
			}

			if (LocalTestProcesses.Count == 0)
			{
				CleanupLocalTest();
				LocalTestStopped.Invoke();
			}
		}
		base._Process(delta);
	}

	public async Task CreateNewSession(string projectFilePath = "", World? worldOverride = null)
	{
		string? targetPlace = null;
		projectFilePath = ProjectSettings.GlobalizePath(projectFilePath);

		if (File.GetAttributes(projectFilePath) == FileAttributes.Directory || projectFilePath.GetExtension() == "gsb")
		{
			string originFilePath = projectFilePath;
			if (projectFilePath.GetExtension() == "gsb")
			{
				projectFilePath += "/../";
			}
			string projectFileRoot = Path.GetFullPath(Path.Join(projectFilePath, Globals.ProjectMetaFileName));
			if (!File.Exists(projectFileRoot))
			{
				Interface.PopupAlert("Couldn't find the project file");
				return;
			}

			if (originFilePath.GetExtension() == "gsb")
			{
				targetPlace = originFilePath;
			}

			projectFilePath = projectFileRoot;
		}

		projectFilePath = projectFilePath.SanitizePath();
		if (GoScriptBuild.Projects.OpenProjects.FocusIfOpen(projectFilePath, targetPlace)) return; // GSB: one copy of a project at a time

		GSB.Print("Opening ", projectFilePath);

		string folder = Path.GetFullPath(Path.Combine(projectFilePath, "../")).SanitizePath();
		CreatorSession session = new()
		{
			ProjectFolderPath = folder,
			ProjectFilePath = projectFilePath
		};
		AddChild(session);

		Interface.StatusBar?.SetStatus("Initializing...");

		Interface.LoadOverlay?.SetTitle("Opening project");
		Interface.LoadOverlay?.SetStatus("Initializing");
		Interface.LoadOverlay?.SetMaxProgress(2);
		Interface.LoadOverlay?.Show();

		try
		{
			await session.Init();

			Interface.StatusBar?.SetStatus("Opening world...");
			Interface.LoadOverlay?.SetStatus("Opening world");
			Interface.LoadOverlay?.SetProgress(1);

			// Open world
			if (targetPlace != null)
			{
				session.OpenWorld(Path.GetRelativePath(folder, targetPlace).SanitizePath(), worldOverride);
			}
			else
			{
				session.OpenMainWorld(worldOverride);
			}

			Sessions.Add(session);

			// Add to recents
			await ProjectManager.AddToRecents(folder);

			// Close startup splash on open file
			StartupSplash.Singleton.Close();
			Interface.StatusBar?.SetEmpty();
			
			// Notify that session is fully ready
			SessionReady?.Invoke(session);
		}
		catch (Exception ex)
		{
			try { File.WriteAllText("/tmp/creator_err.log", ex.ToString()); } catch { }
			GSB.PrintErr(ex);
			Interface.PopupAlert(ex.Message, "Error opening project");
		}
		finally
		{
			Interface.LoadOverlay?.Hide();
		}
	}

	public static void SaveCurrentFile(out float savingTime)
	{
		savingTime = 0f;

		if (World.Current == null) { CreatorService.Interface.StatusBar?.SetStatus("No current game opened, did not save"); return; }
		if (CurrentSession == null) { CreatorService.Interface.StatusBar?.SetStatus("No session, did not save"); return; }
		string placePath = CurrentSession.GlobalizePath(World.Current.WorldFilePath!);
		var start = Time.GetTicksUsec();

		Interface.LoadOverlay?.SetTitle("Saving world");
		Interface.LoadOverlay?.SetStatus("Saving world");
		Interface.LoadOverlay?.SetMaxProgress(3);
		Interface.LoadOverlay?.Show();

		try
		{
			GoScriptBuildFormat.SaveWorldToFile(World.Current, placePath);
		}
		catch (Exception ex)
		{
			Interface.PopupAlert(ex.Message, "Error saving file");
			throw;
		}

		Interface.LoadOverlay?.SetStatus("Saving viewport thumbnail...");
		Interface.LoadOverlay?.SetProgress(1);

		// Capture Creator 3D viewport screenshot as project thumbnail
		try
		{
			if (World.Current.Container is WorldContainer container && container.Viewport3D != null)
			{
				var viewport = container.Viewport3D;
				var texture = viewport.GetTexture();
				if (texture != null)
				{
					var image = texture.GetImage();
					if (image != null)
					{
						string projectFolder = CurrentSession.ProjectFolderPath;
						string thumbnailPath = Path.Join(projectFolder, "thumbnail.png");
						image.SavePng(thumbnailPath);
						GSB.Print($"[CreatorService] Saved project thumbnail to {thumbnailPath}");
					}
				}
			}
		}
		catch (Exception ex)
		{
			GSB.PrintErr($"[CreatorService] Failed to save viewport thumbnail: {ex.Message}");
		}

		Interface.LoadOverlay?.SetStatus("Saving index...");
		Interface.LoadOverlay?.SetProgress(2);

		savingTime = (Time.GetTicksUsec() - start) / 1000f;
		CurrentSession.Save();
		Interface.StatusBar?.SetStatus("Saved to " + placePath + " at " + DateTime.Now.ToString("HH:mm:ss") + " in " + savingTime.ToString("0.00") + " milliseconds");
		GoScriptBuild.Projects.ProjectHistoryDialog.AfterSave(CurrentSession, placePath); // GSB: version history
		Interface.LoadOverlay?.Hide();
	}

	public static void SaveCurrentFile()
	{
		SaveCurrentFile(out _);
	}

	public static void SaveCurrentFileAs()
	{
		if (World.Current == null) { Interface.StatusBar?.SetStatus("No current game opened, did not save"); return; }
		if (CurrentSession == null) { Interface.StatusBar?.SetStatus("No session, did not save"); return; }

		Interface.PromptFileSelect(new()
		{
			Title = "Save as...",
			CurrentDirectory = CurrentSession.ProjectFolderPath,
			Filters = ["*.gsb;GoScriptBuild World"],
			DialogMode = DisplayServer.FileDialogMode.SaveFile,
		}, async paths =>
		{
			try
			{
				string path = paths[0];

			if (!path.EndsWith(".gsb") && !path.EndsWith(".poly"))
			{
				path += ".gsb";
			}

				if (!PathUtils.IsPathInsideDirectory(path, CurrentSession.ProjectFolderPath))
				{
					Interface.PopupAlert("World file cannot be saved outside of project directory.");
					return;
				}

				GoScriptBuildFormat.SaveWorldToFile(World.Current, path);
				CurrentSession.RescanFolder();
			}
			catch (Exception ex)
			{
				Interface.PopupAlert(ex.Message, "Error saving file");
				throw;
			}
		});
	}

	public static async void PackCurrentProject()
	{
		if (World.Current == null) { GSB.Print("No current game opened, did not save"); return; }
		string? exportPath = ProjectSettings.GlobalizePath("res://test.gsbpacked");

		await PackedFormat.PackProjectToFile(World.Current.LinkedSession.ProjectFolderPath, exportPath);
		Interface.StatusBar?.SetStatus("Packed to " + exportPath);
	}

	public static void Redo()
	{
		CurrentGame?.CreatorContext.History.Redo();
	}

	public static void Undo()
	{
		CurrentGame?.CreatorContext.History.Undo();
	}

	public static void OpenScript(Script script)
	{
		if (CurrentSession == null) return;
		if (script.LinkedScript != null)
		{
			string? scriptPath = script.LinkedScript.LinkedPath;
			if (scriptPath == null)
			{
				// TODO: We should have a popup dialog showing invalid references
				Interface.PopupAlert("Script's file reference's invalid, please reinsert the script from the file browser.");
				return;
			}
			GSB.Print("Opening ", scriptPath);
			OpenFile(scriptPath);
		}
		else
		{
			Interface.PopupAlert("Script does not have file reference");
		}
	}

	public static async void OpenFile(string path)
	{
		if (CurrentSession == null) return;
		string pathRelative = path;
		path = CurrentSession.GlobalizePath(path);

		string ext = pathRelative.GetExtension();

		if (ext == "gsb")
		{
			CurrentSession.OpenWorld(pathRelative);
			return;
		}
		else if (ext == "model")
		{
			if (World.Current == null) return;
			await CurrentSession.InsertModel(pathRelative, World.Current.Environment);
			return;
		}
		else if (pathRelative == Globals.ProjectInputMapName)
		{
			Interface.OpenInputManager();
			return;
		}

		PreferredEditorEnum userPref = CreatorSettingsService.Instance.Get<PreferredEditorEnum>(CreatorSettingKeys.CodeEditor.PreferredEditor);

		if (userPref == PreferredEditorEnum.BuiltIn)
		{
			FileTypeEnum codeCompletion = FileTypeEnum.Plaintext;
			if (Globals.ScriptFileExtensions.Contains(path.GetExtension()))
			{
				codeCompletion = FileTypeEnum.Lua;
			}

			Tabs.Singleton.Insert(new Tabs.TextEditorTab()
			{
				Session = CurrentSession,
				TargetPath = pathRelative,
				CodeCompletion = codeCompletion,
				Title = pathRelative.GetFile()
			});
			return;
		}
		else if (userPref == PreferredEditorEnum.VSCode)
		{
			CurrentSession.CreateVSCodeConfig();
			// open in vscode
			System.Diagnostics.Process p = new();

			if (OS.HasFeature("macos"))
			{
				p.StartInfo.FileName = "open";
				p.StartInfo.Arguments = $"-a \"Visual Studio Code\" \"{path}\" \"{CurrentSession.ProjectFolderPath}\"";
			}
			else
			{
				p.StartInfo.FileName = "code";
				p.StartInfo.Arguments = $"\"{path}\" \"{CurrentSession.ProjectFolderPath}\"";
			}

			p.StartInfo.UseShellExecute = true;
			p.StartInfo.WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden;
			p.Start();
			return;
		}
		else if (userPref == PreferredEditorEnum.Zed)
		{
			// open in zed
			System.Diagnostics.Process p = new();

			if (OS.HasFeature("macos"))
			{
				p.StartInfo.FileName = "open";
				p.StartInfo.Arguments = $"-a Zed \"{path}\" \"{CurrentSession.ProjectFolderPath}\"";
			}
			else
			{
				p.StartInfo.FileName = "zed";
				p.StartInfo.Arguments = $"\"{path}\" \"{CurrentSession.ProjectFolderPath}\"";
			}

			p.StartInfo.UseShellExecute = true;
			p.StartInfo.WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden;
			p.Start();
			return;
		}

		OS.ShellOpen(path);
	}

	public override async void _UnhandledKeyInput(InputEvent @event)
	{
		if (@event.IsActionPressed("ui_copy"))
		{
			await Clipboard.SetClipboardToSelected();
		}
		else if (@event.IsActionPressed("ui_paste_into"))
		{
			await Clipboard.PasteClipboard(true);
		}
		else if (@event.IsActionPressed("ui_paste"))
		{
			await Clipboard.PasteClipboard();
		}
		else if (@event.IsActionPressed("stop_playtest"))
		{
			StopLocalTest();
		}
		base._UnhandledKeyInput(@event);
	}

	public override void _Notification(int what)
	{
		if (what == NotificationApplicationFocusIn)
		{
			CurrentSession?.RescanFolder();
		}
	}

	public static ScriptTypeEnum GetScriptTypeFromPath(string filePath)
	{
		string fileName = filePath.GetFile();
		string fileExt = filePath.GetExtension();

		if (!Globals.ScriptFileExtensions.Contains(fileExt))
		{
			return ScriptTypeEnum.Unknown;
		}

		string baseName = fileName.GetBaseName();

		string[] parts = baseName.Split(".");

		string scriptType = "";

		if (parts.Length >= 2)
		{
			scriptType = parts[^1];
		}
		else if (parts.Length == 1)
		{
			scriptType = "";
		}

		return scriptType switch
		{
			"server" => ScriptTypeEnum.Server,
			"client" => ScriptTypeEnum.Client,
			_ => ScriptTypeEnum.Module
		};
	}

	public static string GetScriptNameFromPath(string filePath)
	{
		string fileName = filePath.GetFile();

		// Remove .luau extension
		string baseName = fileName.Replace(".luau", "");

		// Split by dots
		string[] parts = baseName.Split(".");

		string scriptName = "";

		if (parts.Length >= 2)
		{
			scriptName = parts[0];
		}
		else if (parts.Length == 1)
		{
			scriptName = parts[0];
		}

		return scriptName;
	}

	public async void StartLocalTest(bool atCamera = false)
	{
		if (World.Current == null) { GSB.PrintErr("World is null, did not test"); return; }
		World game = World.Current;
		CreatorSession session = game.LinkedSession;

		// Check if current session is already open
		if (SessionToLocalTestID.ContainsKey(session))
		{
			StopLocalTest();
			LocalTestProcesses.Clear();
			CleanupLocalTest();
			LocalTestStopped.Invoke();
		}

		// Save current project
		SaveCurrentFile();

		string debugID = _localTestIDCounter++.ToString();

		LocalTestIDToSession.Add(debugID, session);
		SessionToLocalTestID.Add(session, debugID);
				try
		{
			await StartLocalTestOnEntry(
				session.ProjectFolderPath,
				game.WorldFilePath!,
				debugID,
				GD.RandRange(20000, 30000),
				false,
				atCamera ? game.CreatorContext.Freelook.Position : null,
				atCamera ?
					Mathf.RadToDeg(Mathf.Atan2(game.CreatorContext.Freelook.Forward.X, game.CreatorContext.Freelook.Forward.Z))
					: null
			);
		}
		catch (Exception ex)
		{
			// Say why the test did not start instead of doing nothing.
			GSB.PrintErr(ex);
			Interface.PopupAlert("Could not start the test: " + ex.Message, "Play");
			LocalTestStopped.Invoke();
			return;
		}

		DebugConsole.Singleton.Clear();
		LocalTestStarted.Invoke();
	}

	public async void StartLocalLanHost()
	{
		if (World.Current == null) { GSB.PrintErr("World is null, did not host"); return; }
		World game = World.Current;
		CreatorSession session = game.LinkedSession;

		if (SessionToLocalTestID.ContainsKey(session))
		{
			StopLocalTest();
			LocalTestProcesses.Clear();
			CleanupLocalTest();
			LocalTestStopped.Invoke();
		}

		SaveCurrentFile();

		string debugID = _localTestIDCounter++.ToString();
		LocalTestIDToSession.Add(debugID, session);
		SessionToLocalTestID.Add(session, debugID);
		try
		{
			await StartLocalTestOnEntry(session.ProjectFolderPath, game.WorldFilePath!, debugID, LanHostPort, false, lanHost: true);
		}
		catch (Exception ex)
		{
			GSB.PrintErr(ex);
			Interface.PopupAlert("Could not start the LAN host: " + ex.Message, "Host LAN");
			LocalTestStopped.Invoke();
			return;
		}

		DebugConsole.Singleton.Clear();
		LocalTestStarted.Invoke();
	}

	public async void StartDedicatedLanHost()
	{
		if (World.Current == null) { Interface.PopupAlert("Open a project before hosting a dedicated server."); return; }
		World game = World.Current;
		CreatorSession session = game.LinkedSession;

		if (SessionToLocalTestID.ContainsKey(session))
		{
			StopLocalTest();
			LocalTestProcesses.Clear();
			CleanupLocalTest();
			LocalTestStopped.Invoke();
		}

		SaveCurrentFile();
		string debugID = _localTestIDCounter++.ToString();
		LocalTestIDToSession.Add(debugID, session);
		SessionToLocalTestID.Add(session, debugID);
		try
		{
			await StartLocalTestOnEntry(session.ProjectFolderPath, game.WorldFilePath!, debugID, LanHostPort, false, lanDedicated: true);
		}
		catch (Exception ex)
		{
			GSB.PrintErr(ex);
			Interface.PopupAlert("Could not start the dedicated server: " + ex.Message, "Dedicated Server");
			LocalTestStopped.Invoke();
			return;
		}
		DebugConsole.Singleton.Clear();
		LocalTestStarted.Invoke();
	}

	public void JoinLanServer(string address, int port, string? joinLink = null)
	{
		if (string.IsNullOrWhiteSpace(address) || port is < 1 or > 65535)
		{
			Interface.PopupAlert("Enter a valid server address and port.");
			return;
		}
		// GSB: a server listed on the website needs a join ticket; get one first (joinLink "" = not listed).
		if (joinLink == null) { GoScriptBuild.Hosting.ListedJoin.Begin(address, port, link => JoinLanServer(address, port, link), why => Interface.PopupAlert(why, "Join Server")); return; }

		List<string> args = [];
		if (Globals.IsInGDEditor)
		{
			args.AddRange(["--path", ProjectSettings.GlobalizePath("res://")]);
		}
		args.AddRange(GoScriptBuild.Hosting.ListedJoin.ChildArgs(joinLink, address, port));
		AddServerDirectoryArgument(args);
		args.AddRange("--rendering-method", RenderingDeviceSwitcher.GetCurrentDriverName());
		args.Add("-rmswignore");

		int processID = OS.CreateProcess(OS.GetExecutablePath(), [.. args]);
		if (processID <= 0)
		{
			Interface.PopupAlert("Could not start the game client.");
			return;
		}

		LocalTestProcesses.Add(processID);
		Globals.RegisterChildProcessPid(processID);
		LocalTestStarted.Invoke();
	}

	public async Task StartLocalTestOnEntry(string projectPath, string entryPath, string debugID, int port, bool isSubplace, Vector3? spawnPos = null, float? spawnRot = null, bool lanHost = false, bool lanDedicated = false)
	{
		string tempPath = GoScriptBuild.Projects.LocalTestFiles.Folder(); // GSB: on disk; /tmp is often memory
		string placeFilePath = tempPath.PathJoin("pt_test_" + new DateTimeOffset(DateTime.Now).Millisecond + ".zip");

		await GoScriptBuild.Projects.LocalTestFiles.PackForTest(projectPath, placeFilePath, Interface.LoadOverlay.CreateProgressReporter("Starting local test..."), !lanHost && !lanDedicated); // GSB: fast, on disk, Creator idles
		Interface.LoadOverlay?.Hide();
		string banFilePath = Path.Join(projectPath, ".gsb", "bans.txt");
		StartLocalTestServer(placeFilePath, entryPath, debugID, port, isSubplace, spawnPos, spawnRot, lanHost, lanDedicated, banFilePath);
	}

	private void StartLocalTestServer(string placeFilePath, string entryPath, string debugID, int port, bool isSubplace = false, Vector3? spawnPos = null, float? spawnRot = null, bool lanHost = false, bool lanDedicated = false, string banFilePath = "")
	{
		string exePath = OS.GetExecutablePath();

		List<string> args = ["--log-file", "user://logs/server.log"];
		if (lanHost || lanDedicated)
		{
			args.AddRange(["-ltchild", lanHost ? "-lan-host" : "-lan-dedicated", "-world", placeFilePath]);
		}
		else
		{
			args.AddRange(["-solo", placeFilePath]);
		}
		args.AddRange(["-entry", entryPath, "-debug", $"127.0.0.1:{DebugServer.Port}", "-debug-id", debugID, "-port", port.ToString()]);
		if (lanHost || lanDedicated)
		{
			AddServerDirectoryArgument(args);
			AddServerAccountArguments(args);
			args.AddRange(["-maxplayers", LanHostMaxPlayers.ToString()]);
			// Players sign in with their goscriptbuild.com account (token validated by the website); no per-server accounts.
			if (!string.IsNullOrWhiteSpace(LanHostName))
			{
				args.AddRange(["-lan-name", LanHostName]);
			}
			if (!string.IsNullOrWhiteSpace(LanHostGenre))
			{
				args.AddRange(["-lan-genre", LanHostGenre]);
			}
			string dataDir = !string.IsNullOrWhiteSpace(banFilePath)
				? Path.GetDirectoryName(banFilePath) ?? ""
				: Path.Join(CurrentSession?.ProjectFolderPath ?? "", ".gsb");
			if (!string.IsNullOrWhiteSpace(dataDir))
			{
				args.AddRange(["-datadir", dataDir]);
			}
			if (!string.IsNullOrWhiteSpace(banFilePath))
			{
				args.AddRange(["-banfile", banFilePath]);
			}
		}

		if (spawnPos != null)
		{
			args.AddRange(["-spawnpos", $"v{(int)spawnPos.Value.X},{(int)spawnPos.Value.Y},{(int)spawnPos.Value.Z}"]);
		}
		if (spawnRot != null)
		{
			args.AddRange(["-spawnrot", $"v{spawnRot}"]);
		}

		if (isSubplace)
		{
			args.AddRange(["-subworld"]);
		}
		else
		{
			args.AddRange(["-nplr", LocalTestPlayerCount.ToString()]);
		}

		if (lanDedicated || !OS.HasFeature("serverpov"))
		{
			args.InsertRange(0, ["--headless"]);
		}

		if (Globals.IsInGDEditor)
		{
			args.InsertRange(0, ["--path", ProjectSettings.GlobalizePath("res://")]);
			args.InsertRange(0, ["--remote-debug", "tcp://127.0.0.1:6007"]);
		}

		// Apply Creator token for loading unapproved assets
		if (!lanHost && !lanDedicated && GoScriptBuildCreatorAPI.Token != string.Empty)
		{
			args.InsertRange(0, ["-ctoken", GoScriptBuildCreatorAPI.Token]);
		}

		args.AddRange("--rendering-method", RenderingDeviceSwitcher.GetCurrentDriverName());

		// Ignore rendering method switcher flag, use the same one as creator's
		args.Add("-rmswignore");

		LocalTestWorlds.Add(placeFilePath);

		int procID = OS.CreateProcess(exePath, [.. args]);
		GSB.Print("Starting server with args: ", GoScriptBuild.Security.LogRedaction.JoinArgs(args));

		LocalTestProcesses.Add(procID);
		Globals.RegisterChildProcessPid(procID);
	}

	private static void AddServerDirectoryArgument(List<string> args)
	{
		string endpoint = CreatorSettingsService.Instance.Get<string>(CreatorSettingKeys.Network.ServerDirectoryUrl).Trim();
		if (!string.IsNullOrWhiteSpace(endpoint))
		{
			args.AddRange(["-server-directory-url", endpoint]);
		}
	}

	private static void AddServerAccountArguments(List<string> args)
	{
		string endpoint = CreatorSettingsService.Instance.Get<string>(CreatorSettingKeys.Network.ServerAccountEndpoint).Trim();
		string secret = CreatorSettingsService.Instance.Get<string>(CreatorSettingKeys.Network.ServerAccountSecret);
		if (!string.IsNullOrWhiteSpace(endpoint))
		{
			args.AddRange(["-server-auth-url", endpoint]);
		}
		if (!string.IsNullOrWhiteSpace(secret))
		{
			args.AddRange(["-server-auth-secret", secret]);
		}
	}

	public async void StopLocalTest()
	{
		if (!LocalTestActive) return;
		foreach (int item in LocalTestProcesses)
		{
			OS.Kill(item);
		}
		DebugServer.SendTerminateProgram();
	}

	public static void MigrateCoordinates(World root)
	{
		string worldFilePath = root.WorldFilePath!;
		root.ForceDelete();
		root.LinkedSession.OpenWorld(worldFilePath, migrateCoords: true);
	}

	private void CleanupLocalTest()
	{
		foreach (string item in LocalTestWorlds)
		{
			try
			{
				File.Delete(item);
			}
			catch (Exception ex)
			{
				GSB.PrintErr(ex);
			}
		}
		LocalTestWorlds.Clear();
		LocalTestIDToSession.Clear();
		SessionToLocalTestID.Clear();
	}

	private static void CleanupSessions()
	{
		foreach (var session in Sessions)
		{
			session.Dispose();
		}
	}
}

[ScriptEnum("CreatorToolMode", IsCreatorOnly = true)]
public enum ToolModeEnum
{
	Select,
	Move,
	Rotate,
	Scale,
	Paint,
	Brush,
	Terrain
}

public enum ScriptTypeEnum
{
	Server,
	Client,
	Module,
	Unknown
}

public enum FileTypeEnum
{
	Plaintext,
	Lua
}
