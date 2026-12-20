// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Shared;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace GoScriptBuild.Creator.LSP;

/// <summary>
/// Built-in Luau and JSON templates for the script editor. The list is merged
/// into the normal code completion popup, so Tab accepts the highlighted
/// template and the mouse wheel or arrow keys scroll the list.
/// </summary>
public static class LuaTemplateIndex
{
	public readonly record struct Template(string Key, string Detail, string Body, bool Json);

	private static readonly List<Template> _user = [];

	public static readonly Template[] BuiltIn =
	[
		new("func", "A named function with typed arguments", "local function doThing(part: Part)\n    print(\"Hello from\", part.Name)\nend\n\ndoThing(script.Parent)", false),
		new("function", "A plain function", "local function name()\n    \nend", false),
		new("if", "If / else block", "if condition then\n    \nelse\n    \nend", false),
		new("fori", "Counted for loop", "for i = 1, 10 do\n    print(i)\nend", false),
		new("forp", "Loop over a table", "for key, value in pairs(list) do\n    print(key, value)\nend", false),
		new("while", "While loop with a wait", "while true do\n    wait(1)\nend", false),
		new("repeat", "Repeat / until loop", "repeat\n    wait(1)\nuntil done", false),
		new("pcall", "Safe call that never crashes the world", "local ok, result = pcall(function()\n    return 1 + 1\nend)\nif not ok then\n    warn(\"failed:\", result)\nend", false),
		new("touched", "Touched handler on a Part", "local part: Part = script.Parent\n\npart.Touched:Connect(function(hit: Physical)\n    print(hit.Name, \"touched\", part.Name)\nend)", false),
		new("playeradded", "Player join handler", "Players.PlayerAdded:Connect(function(player: Player)\n    print(player.Name, \"joined\")\nend)", false),
		new("playerremoved", "Player leave handler and save point", "Players.PlayerRemoved:Connect(function(player: Player)\n    print(player.Name, \"left\")\nend)", false),
		new("datastore", "Datastore read on join", "local ds = Datastore:GetDatastore(\"PlayerData\")\n\nPlayers.PlayerAdded:Connect(function(player: Player)\n    local ok, coins = pcall(function()\n        return ds:GetAsync(tostring(player.UserID) .. \"_coins\")\n    end)\n    if not ok or coins == nil then coins = 0 end\n    print(player.Name, \"has\", coins, \"coins\")\nend)", false),
		new("savedata", "Datastore write on leave", "local ds = Datastore:GetDatastore(\"PlayerData\")\n\nPlayers.PlayerRemoved:Connect(function(player: Player)\n    pcall(function()\n        ds:SetAsync(tostring(player.UserID) .. \"_coins\", 100)\n    end)\nend)", false),
		new("event", "NetworkEvent client to server", "local event = Hidden:WaitChild(\"DoorEvent\")\nlocal msg = NetMessage:New()\nmsg:AddString(\"action\", \"open\")\nevent:InvokeServer(msg)", false),
		new("eventlisten", "NetworkEvent listener on the server", "local event = Hidden:WaitChild(\"DoorEvent\")\n\nevent.InvokedServer:Connect(function(sender: Player, msg: NetMessage)\n    print(sender.Name, msg:GetString(\"action\"))\nend)", false),
		new("tween", "Tween a Part position", "local part: Part = script.Parent\nlocal tween = Tween:NewTween()\n\ntween:TweenPosition(part, part.Position + Vector3.New(0, 10, 0), 2)\ntween.Finished:Wait()", false),
		new("input", "Button input in a ClientScript", "local interact = Input:GetButton(\"Interact\")\n\ninteract.Pressed:Connect(function()\n    print(\"Interacted!\")\nend)", false),
		new("update", "Per-frame update function", "function _Update()\n    \nend", false),
		new("tags", "Tag helpers", "part:AddTag(\"interactable\")\nif part:HasTag(\"interactable\") then\n    part:RemoveTag(\"interactable\")\nend", false),
		new("print", "Debug print", "print(\"value:\", value)", false),
		new("wait", "Wait one second", "wait(1)", false),
		new("object", "A JSON object", "{\n    \"name\": \"value\"\n}", true),
		new("array", "A JSON array", "[\n    \"first\",\n    \"second\"\n]", true),
		new("kv", "One JSON key and string", "\"key\": \"value\"", true),
		new("num", "One JSON number", "\"key\": 0", true),
		new("bool", "One JSON true or false", "\"key\": true", true),
		new("null", "One JSON null", "\"key\": null", true),
		new("settings", "Round settings JSON", "{\n    \"roundSeconds\": 120,\n    \"maxPlayers\": 32,\n    \"capturePoints\": 3\n}", true),
		new("asset", "Asset metadata JSON", "{\n    \"name\": \"My Item\",\n    \"asset_type\": \"hat\",\n    \"price_coins\": 100\n}", true),
		new("world", "World config JSON", "{\n    \"name\": \"My World\",\n    \"maxPlayers\": 20,\n    \"map\": \"map.tscn\"\n}", true),
	];

	/// <summary>Loads optional project templates from .gsb/luau/templates.json.</summary>
	public static void LoadUserTemplates(string projectFolder)
	{
		_user.Clear();
		if (string.IsNullOrWhiteSpace(projectFolder)) return;

		string path = Path.Combine(projectFolder, ".gsb", "luau", "templates.json");
		if (!File.Exists(path)) return;

		try
		{
			using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
			if (doc.RootElement.ValueKind != JsonValueKind.Array) return;

			foreach (JsonElement item in doc.RootElement.EnumerateArray())
			{
				string key = item.TryGetProperty("key", out JsonElement k) ? k.GetString() ?? "" : "";
				string body = item.TryGetProperty("body", out JsonElement b) ? b.GetString() ?? "" : "";
				if (key.Length == 0 || body.Length == 0) continue;

				string detail = item.TryGetProperty("detail", out JsonElement d) ? d.GetString() ?? "Project template" : "Project template";
				bool json = item.TryGetProperty("json", out JsonElement j) && j.ValueKind == JsonValueKind.True;
				_user.Add(new Template(key, detail, body, json));
			}

			GSB.Print($"Loaded {_user.Count} project script template(s)");
		}
		catch (Exception e)
		{
			GSB.PrintErr("Could not read .gsb/luau/templates.json: " + e.Message);
		}
	}

	/// <summary>
	/// Templates that match what is typed before the caret. An empty word shows
	/// the whole list so Tab can open it on a blank line.
	/// </summary>
	public static List<CodeEditCompletionItem> For(string word, bool jsonFile)
	{
		string needle = (word ?? string.Empty).Trim().ToLowerInvariant();
		List<CodeEditCompletionItem> items = [];

		foreach (Template t in BuiltIn.Concat(GoScriptBuild.Scripting.ScriptTemplates.Extra).Concat(_user)) // more templates (proprietary)
		{
			if (t.Json != jsonFile) continue;
			if (needle.Length > 0 && !t.Key.StartsWith(needle, StringComparison.Ordinal) && !t.Key.Contains(needle, StringComparison.Ordinal)) continue;

			items.Add(new CodeEditCompletionItem
			{
				DisplayText = t.Key,
				Detail = t.Detail,
				InsertText = t.Body,
				Kind = CodeEdit.CodeCompletionKind.PlainText,
			});
		}

		return items;
	}
}
