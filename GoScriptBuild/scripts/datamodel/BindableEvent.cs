// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using GoScriptBuild.Attributes;
using GoScriptBuild.Scripting;

namespace GoScriptBuild.Datamodel;

[Instantiable]
public sealed partial class BindableEvent : Instance
{
	[ScriptProperty] public GSBSignal Invoked { get; private set; } = new();

	[ScriptMethod]
	public void Invoke(params object?[] par)
	{
		Invoked.InvokeDirect(par);
	}
}
