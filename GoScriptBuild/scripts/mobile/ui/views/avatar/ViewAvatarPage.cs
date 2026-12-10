// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace GoScriptBuild.Mobile.UI;

public partial class ViewAvatarPage : MobileViewBase
{
	//private GoScriptBuildModel _goscriptbuildn = null!;


	public override void _Ready()
	{
		//_goscriptbuildn.LoadAppearance(GoScriptBuildMobileAuthAPI.CurrentUserInfo.Id);
	}

	public override void ShowView(object? args)
	{
		base.ShowView(args);
		StrikeAPose();
	}

	private static void StrikeAPose()
	{
		//_goscriptbuildn.Animator.PlayOneShotAnimation("avataredit_pose" + Mathf.Round(GD.RandRange(1, 3)));
	}
}
