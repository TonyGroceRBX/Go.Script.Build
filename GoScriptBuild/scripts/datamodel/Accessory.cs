// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using System.Collections.Generic;

namespace GoScriptBuild.Datamodel;

[Instantiable]
public partial class Accessory : Dynamic
{
	private CharacterModel? _targetCharacter;
	private GoScriptBuildModel.CharacterAttachmentEnum _targetAttachment;
	private RemoteTransform3D? remoteTransform;

	[Editable, ScriptProperty]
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
		remoteTransform?.QueueFree();
		Dynamic attachment = _targetCharacter.GetAttachment(TargetAttachment);
		remoteTransform = new()
		{
			UseGlobalCoordinates = true,
			UpdatePosition = true,
			UpdateRotation = true,
			UpdateScale = false
		};
		// Make remoteTransform a child of this Accessory node so it can drive the Accessory's transform
		GDNode.AddChild(remoteTransform, @internal: Node.InternalMode.Back);
		// RemotePath: path from this Accessory to the attachment node (HeadAttachment on headSurface)
		remoteTransform.RemotePath = GDNode.GetPathTo(attachment.GDNode);
		// Reparent any Mesh children under remoteTransform so they follow the attachment node
		// and move/tilt locked with the head during every animation.
		var childrenToMove = new List<Node>();
		foreach (Node child in GDNode.GetChildren())
		{
			if (child != remoteTransform && child is Mesh)
				childrenToMove.Add(child);
		}
		foreach (Node child in childrenToMove)
			child.Reparent(remoteTransform);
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
		remoteTransform?.QueueFree();
		remoteTransform = null;
	}
}
