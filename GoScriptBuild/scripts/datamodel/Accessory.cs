// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;

namespace GoScriptBuild.Datamodel;

[Instantiable]
public partial class Accessory : Dynamic
{
	private CharacterModel? _targetCharacter;
	private GoScriptBuildModel.CharacterAttachmentEnum _targetAttachment;
	private RemoteTransform3D? remoteTransform;

	[Editable, ScriptProperty, SyncVar]
	public GoScriptBuildModel.CharacterAttachmentEnum TargetAttachment
	{
		get => _targetAttachment;
		set
		{
			_targetAttachment = value;
			RefreshAttachment();
			OnPropertyChanged();
		}
	}

	private void RefreshAttachment()
	{
		if (_targetCharacter == null || !GDNode.IsInsideTree()) { return; }
		Detach();
		Dynamic attachment = _targetCharacter.GetAttachment(TargetAttachment);
		// Dynamic already propagates size to the child mesh. Scaling the Godot
		// transform as well squares the crown scale on replicated characters.
		if (TargetAttachment == CharacterModel.CharacterAttachmentEnum.Head && _targetCharacter is GoScriptBuildModel)
			Size = attachment.GDNode3D.GlobalBasis.Scale;
		remoteTransform = new()
		{
			UseGlobalCoordinates = true,
			UpdatePosition = true,
			UpdateRotation = true,
			UpdateScale = false
		};
		// The animated socket drives the accessory, never the reverse. Keep mesh
		// children on the accessory so refreshing the socket cannot free them.
		attachment.GDNode.AddChild(remoteTransform, @internal: Node.InternalMode.Back);
		remoteTransform.RemotePath = remoteTransform.GetPathTo(GDNode);
		remoteTransform.ForceUpdateCache();
	}

	private void Detach()
	{
		if (GodotObject.IsInstanceValid(remoteTransform))
		{
			remoteTransform!.RemotePath = new NodePath();
			remoteTransform.QueueFree();
		}
		remoteTransform = null;
	}

	public override void EnterTree()
	{
		base.EnterTree();
		if (Parent is CharacterModel c)
		{
			_targetCharacter = c;
		}
		RefreshAttachment();
	}

	public override void ExitTree()
	{
		base.ExitTree();
		_targetCharacter = null;
		Detach();
	}
}
