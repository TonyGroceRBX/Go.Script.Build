// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Creator.UI;
using GoScriptBuild.Creator.Utils;
using GoScriptBuild.Creator.Settings;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Datamodel.Creator;
using GoScriptBuild.Formats;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GoScriptBuild.Creator.Managers;

public static class PublishManager
{
	/// <returns>True when the site stored the world.</returns>
	public static async Task<bool> PublishProject(string projectPath, int placeID = 0)
	{
		var loadOverlay = CreatorService.Interface.LoadOverlay;
		try
		{
			var metadata = PackedFormat.ReadProjectMetadata(File.ReadAllText(projectPath.PathJoin(Globals.ProjectMetaFileName)));

			var packed = await PackedFormat.PackProject(projectPath, loadOverlay.CreateProgressReporter("Publishing world"));

			loadOverlay?.SetStatus("Saving the world…");
			CreatorPublishResponse publishRes = await GoScriptBuildCreatorAPI.UploadWorld(packed, placeID, metadata.MainWorld);

			OpenLinkIfWeb(publishRes.Link);
			// The site now keeps the packed world for this listing.
			CreatorService.Interface.StatusBar?.SetStatus(publishRes.Restarting
				? "Published! Your live dedicated server is restarting with the new update."
				: $"World published to the website ({(publishRes.Bytes / 1024.0):0} KB).");
			return true;
		}
		catch (Exception ex)
		{
			GSB.PrintErr(ex);
			CreatorService.Interface.PopupAlert(ex.Message);
			return false;
		}
		finally
		{
			// Always close the overlay. A stuck overlay blocked the editor from closing.
			loadOverlay?.Hide();
		}
	}

	/// <summary>Opens only a real http(s) page, and only when the setting is on.</summary>
	private static void OpenLinkIfWeb(string? link)
	{
		if (string.IsNullOrWhiteSpace(link)) return;
		if (!link.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
			!link.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
		if (GoScriptBuildCreatorAPI.IsLocalMode) return;
		if (!CreatorSettingsService.Instance.Get<bool>(CreatorSettingKeys.Creator.OpenWebAfterPublish)) return;
		OS.ShellOpen(link);
	}

	public static async Task PublishModel(Instance target, int modelID = 0)
	{
		var loadOverlay = CreatorService.Interface.LoadOverlay;
		try
		{
			byte[] packed = await PackedFormat.PackModel(target, loadOverlay.CreateProgressReporter("Publishing model"));

			CreatorService.Interface.LoadOverlay?.SetStatus("Uploading now...");

			CreatorPublishResponse publishRes = await GoScriptBuildCreatorAPI.UploadModel(packed, modelID, target.Name);

			OpenLinkIfWeb(publishRes.Link);

			// The site either takes the model at once or holds it for review.
			CreatorService.Interface.StatusBar?.SetStatus(publishRes.Status == "approved"
				? $"\"{target.Name}\" is on the website library"
				: $"\"{target.Name}\" was sent to the website for review");
		}
		catch (Exception ex)
		{
			GSB.PrintErr(ex);
			CreatorService.Interface.PopupAlert(ex.Message);
		}
		finally
		{
			loadOverlay?.Hide();
		}
	}

	/*
	public static async Task PublishAddon(ServerScript target, int placeID = 0)
	{
		CreatorService.Interface.LoadOverlay?.SetTitle("Publishing addon...");
		CreatorService.Interface.LoadOverlay?.SetStatus("Packing addon...");
		CreatorService.Interface.LoadOverlay?.Show();

		byte[] packed = await PackedFormat.PackAddon(target);

		CreatorService.Interface.LoadOverlay?.SetStatus("Uploading now...");

		CreatorPublishResponse publishRes = await GoScriptBuildCreatorAPI.UploadAddon(packed, placeID);
		CreatorService.Interface.LoadOverlay?.Hide();

		if (CreatorSettings.Singleton.GetSetting<bool>("Creator.OpenWebAfterPublish")!)
			OS.ShellOpen(publishRes.Link);
		CreatorService.Interface.StatusBar?.SetStatus("Addon published");
	}
	*/
}
