// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Creator.LSP.Schemas;
using GoScriptBuild.Creator.Settings;
using GoScriptBuild.Shared;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GoScriptBuild.Creator.LSP;

public static class LuaFormatService
{
	public static async Task<string> FormatScriptAsync(string scriptPath, string scriptText)
	{
		try
		{
			string formatArgs = "";
			if (!LuaFormatService.HasFormatConfig(scriptPath))
			{
				IndentationModeEnum indentationMode = CreatorSettingsService.Instance.Get<IndentationModeEnum>(CreatorSettingKeys.CodeEditor.IndentationMode);
				int indentationSize = CreatorSettingsService.Instance.Get<int>(CreatorSettingKeys.CodeEditor.IndentationSize);
				string indentModeString = indentationMode == IndentationModeEnum.Tabs
					? "tabs"
					: "spaces";

				formatArgs +=
					$"--indent-type {indentModeString} " +
					$"--indent-width {indentationSize}";
			}

			var process = Process.Start(new ProcessStartInfo
			{
				FileName = NativeBinHelper.ResolveStyLuaBinPath(),
				Arguments = $"{formatArgs} --stdin-filepath \"{scriptPath}\" -",
				RedirectStandardInput = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
				CreateNoWindow = true,
			})!;

			await process.StandardInput.WriteAsync(scriptText);
			process.StandardInput.Close();

			string formatted = await process.StandardOutput.ReadToEndAsync();
			await process.WaitForExitAsync();

			if (process.ExitCode != 0)
			{
				string err = await process.StandardError.ReadToEndAsync();
				GSB.PrintErr($"StyLua failed: {err}");
				return scriptText;
			}

			return formatted;
		}
		catch (Exception ex)
		{
			GSB.PrintErr($"Formatting failed: {ex.Message}");
			return scriptText;
		}
	}

	public static bool HasFormatConfig(string scriptPath)
	{
		string? dir = Path.GetDirectoryName(scriptPath);
		while (dir != null)
		{
			if (
				File.Exists(Path.Join(dir, "stylua.toml")) ||
				File.Exists(Path.Join(dir, ".stylua.toml")) ||
				File.Exists(Path.Join(dir, ".editorconfig"))
			) return true;
			dir = Path.GetDirectoryName(dir);
		}
		return false;
	}
}
