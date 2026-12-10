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
		// Reparent any Mesh/Part children under remoteTransform so they move/tilt locked
		// with the head during every animation. Use keepGlobalTransform=false so the child's
		// local Position (default Vector3.Zero = right on top-center of HeadAttachment) is
		// preserved relative to the attachment pivot; editing Part.Position in Properties/gizmo
		// still offsets the child from that pivot.
		var childrenToMove = new List<Node3D>();
		foreach (Node child in GDNode.GetChildren())
		{
			if (child != remoteTransform && child is Node3D n3d)
				childrenToMove.Add(n3d);
		}
		foreach (Node3D child in childrenToMove)
			child.Reparent(remoteTransform, keepGlobalTransform: false);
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
