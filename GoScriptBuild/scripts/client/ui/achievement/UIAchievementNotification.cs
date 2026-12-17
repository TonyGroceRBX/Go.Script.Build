// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using System;
using System.Threading.Tasks;

namespace GoScriptBuild.Client.UI.Notification;

public partial class UIAchievementNotification : UINotificationBase
{
	private const int NotifyTimeout = 10;
	public const string DefaultTitle = "Achievement unlocked";
	[Export] public AnimationPlayer AnimPlay = null!;
	[Export] public Label AchievementTitle = null!;
	// Keeps the scene's default badge: world achievements on the website have no picture.
	[Export] public TextureRect AchievementTexture = null!;
	[Export] public AudioStreamPlayer _soundPlay = null!;
	private bool _playing = false;

	public override async void Fire(object? data)
	{
		if (data is AchievementNotifyPayload payload)
		{
			try
			{
				Visible = false;
				AchievementTitle.Text = await LoadName(payload.Id);
				AnimPlay.Play("appear");

				if (NotificationCenter.CoreUI.Root.Achievements.UseAchievementSound)
				{
					_soundPlay.Play();
				}
			}
			catch
			{
				QueueFree();
				throw;
			}
		}
		else
		{
			QueueFree();
		}
	}

	// Achievement ids belong to the world's own list on the website, not to the catalog:
	// looking them up as store items showed another item's name and picture.
	private async Task<string> LoadName(int achievementId)
	{
		int world = NotificationCenter.CoreUI.Root.WorldID;
		if (world <= 0) return DefaultTitle;
		try
		{
			return NameFor(await GoScriptBuildAPI.GetWorldAchievements(world), achievementId);
		}
		catch (Exception e)
		{
			GSB.PrintWarn("Could not load the achievement name: ", e.Message);
			return DefaultTitle;
		}
	}

	public static string NameFor(APIWorldAchievementList list, int achievementId)
	{
		foreach (APIWorldAchievement achievement in list.Achievements ?? [])
		{
			if (achievement.Id == achievementId && !string.IsNullOrWhiteSpace(achievement.Name)) return achievement.Name;
		}
		return DefaultTitle;
	}

	private async void Timeout()
	{
		await ToSignal(GetTree().CreateTimer(NotifyTimeout), SceneTreeTimer.SignalName.Timeout);
		if (IsInstanceValid(this) && !_playing)
		{
			QueueFree();
		}
	}

	public struct AchievementNotifyPayload
	{
		public int Id;
	}
}
