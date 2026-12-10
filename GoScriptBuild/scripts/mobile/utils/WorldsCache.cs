// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using GoScriptBuild.Schemas.API;
using GoScriptBuild.Utils;
using System.Threading.Tasks;

namespace GoScriptBuild.Mobile.Utils;

public static class WorldsCache
{
	private static Task<APIWorldsRoot>? _request;

	public static Task<APIWorldsRoot> GetWorlds()
	{
		if (_request == null || _request.IsFaulted || _request.IsCanceled)
		{
			_request = GoScriptBuildAPI.GetWorlds();
		}

		return _request;
	}

	public static void Clear()
	{
		_request = null;
	}
}
