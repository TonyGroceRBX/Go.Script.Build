// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using GoScriptBuild.Client.UI;

namespace GoScriptBuild.Datamodel;

[Static("PlayerGUI")]
public partial class PlayerGUI : Instance
{
	private const string TouchControlsPath = "res://scenes/client/ui/touch_controls.tscn";
	internal InputFallbackBase InputFallback = null!;
	internal Control PromptLayer = null!;

	public override Node CreateGDNode()
	{
		return new CanvasLayer();
	}

	public override void InitGDNode()
	{
		base.InitGDNode();
		InputFallback = new InputFallbackBase() { FocusMode = Control.FocusModeEnum.Click, MouseFilter = Control.MouseFilterEnum.Pass };
		GDNode.AddChild(InputFallback, @internal: Node.InternalMode.Front);
		InputFallback.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		PromptLayer = new Control() { MouseFilter = Control.MouseFilterEnum.Ignore };
		GDNode.AddChild(PromptLayer, @internal: Node.InternalMode.Front);
		PromptLayer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
	}

	internal void GrabFocus()
	{
		InputFallback.GrabFocus();
	}

	internal void SetCursorShape(Control.CursorShape shape)
	{
		InputFallback.MouseDefaultCursorShape = shape;
	}

	private CanvasItem? _touchControls;

	public override void Init()
	{
		Root.Loaded.Once(OnGameReady);
		base.Init();
	}

	private void OnGameReady()
	{
		if (Root.SessionType != World.SessionTypeEnum.Client || Root.Network.IsServer) return;
		GoScriptBuild.Touch.TouchPad.Start(TouchTestChanged); // GSB
		if (GoScriptBuild.Touch.TouchPad.Testing) TouchTestChanged();
		else if (Root.Input.IsTouchscreen) AddTouchControls();
	}

	/// <summary>GSB: phone controls on a PC only while its player turned them on for testing.</summary>
	private void TouchTestChanged()
	{
		if (IsDeleted || Root == null) return;
		bool on = GoScriptBuild.Touch.TouchPad.Testing;
		Root.Input.SetTouchTest(on);
		if (on) AddTouchControls();
		else
		{
			GoScriptBuild.Touch.TouchPad.Close();
			_touchControls?.QueueFree();
			_touchControls = null;
		}
		Root.CoreUI?.RefreshCoreUIsVisibility();
	}

	private void AddTouchControls()
	{
		if (_touchControls != null) return;
		PackedScene packed2 = GD.Load<PackedScene>(TouchControlsPath);
		Node touchUI = packed2.Instantiate();
		GDNode.AddChild(touchUI, true, @internal: Node.InternalMode.Back);
		_touchControls = touchUI as CanvasItem;
		GoScriptBuild.Touch.TouchPad.Open(Root, GDNode, touchUI.GetNodeOrNull<Control>("JoystickArea")); // GSB: fire, aim, the creator's TouchButtons
		ShowTouchControls(Root.CoreUI?.UseTouchControls ?? true);
	}

	internal void ShowTouchControls(bool shown)
	{
		if (_touchControls == null) return;
		_touchControls.Visible = shown;
		_touchControls.ProcessMode = shown ? Node.ProcessModeEnum.Inherit : Node.ProcessModeEnum.Disabled; // a hidden camera area would still get drags
	}
}
