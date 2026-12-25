// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel;
using System.Collections.Generic;

namespace GoScriptBuild.Client.UI;

public partial class UIEmoteWheel : Control
{
	public bool EmoteWheelActive = false;
	public const string EmoteIconPath = "res://assets/textures/client/ui/emotes/icons/";
	private const string EmoteItemPath = "res://scenes/client/ui/emotes/emote_item.tscn";
	private const string EmoteDividerPath = "res://scenes/client/ui/emotes/emote_divider.tscn";

	private PackedScene _emoteItemPacked = null!;
	private PackedScene _dividerPacked = null!;

	[Export] private Control _emoteCursor = null!;
	[Export] private Control _emotePivot = null!;
	[Export] private Control _emoteTarget = null!;
	[Export] private Control _emoteContainer = null!;
	[Export] private Button _closeButton = null!;
	[Export] private AnimationPlayer _animPlay = null!;

	private readonly Dictionary<string, UIEmoteItem> _keyToItem = [];
	private UIEmoteItem? _oldItem = null;
	private bool _hoveringClose = false;
	private string[] _names = []; // GSB: the world's own emotes and the built-in ones

	public bool UseEmoteWheel = true;

	public override void _Ready()
	{
		_emoteItemPacked = GD.Load<PackedScene>(EmoteItemPath);
		_dividerPacked = GD.Load<PackedScene>(EmoteDividerPath);
		_closeButton.MouseEntered += OnCloseMouseEntered;
		_closeButton.MouseExited += OnCloseMouseExited;
	}

	private void OnCloseMouseEntered()
	{
		_hoveringClose = true;
		_emoteCursor.Visible = false;
	}

	private void OnCloseMouseExited()
	{
		_hoveringClose = false;
		_emoteCursor.Visible = true;
	}

	public void ToggleEmoteWheel()
	{
		if (!UseEmoteWheel) return;
		EmoteWheelActive = !EmoteWheelActive;
		if (EmoteWheelActive)
		{
			OpenEmoteWheel();
		}
		else
		{
			CloseEmoteWheel();
		}
	}

	public void OpenEmoteWheel()
	{
		if (!UseEmoteWheel) return;
		GrabFocus();
		EmoteWheelActive = true;
		_oldItem?.IsActive = false;
		_oldItem = null;
		Refresh();
		_animPlay.Play("open");
	}

	public void CloseEmoteWheel()
	{
		ReleaseFocus();
		EmoteWheelActive = false;
		_animPlay.Play("close");
	}

	// The list is read when the wheel opens: a world may add or take away emotes while it runs.
	private void Refresh()
	{
		foreach (Node child in _emoteContainer.GetChildren())
		{
			_emoteContainer.RemoveChild(child);
			child.QueueFree();
		}
		_keyToItem.Clear();
		_names = GoScriptBuild.Avatar.EmoteWheelList.For(CoreUIRoot.Singleton?.Root);
		// GSB: a phone or a small window is lower than the wheel, and its top and bottom emotes were off the screen.
		Control wheel = _emotePivot.GetParent<Control>();
		wheel.PivotOffset = wheel.Size / 2f;
		wheel.Scale = Vector2.One * GoScriptBuild.Avatar.EmoteWheelList.Fit(GetViewportRect().Size);
		PlaceEmotes();
		PlaceDividers();
	}

	private void PlaceEmotes()
	{
		int count = _names.Length;
		if (count == 0) return;
		float step = Mathf.Tau / count;
		for (int i = 0; i < count; i++)
		{
			_emotePivot.Rotation = Mathf.Pi + (step * i);
			AddEmoteAtTarget(_names[i]);
		}
	}

	private void PlaceDividers()
	{
		int count = _names.Length;
		if (count < 2 || _dividerPacked == null) return;
		float step = Mathf.Tau / count;
		for (int i = 0; i < count; i++)
		{
			// Divider angle = halfway between emotes, starting at 180 degrees
			float angle = Mathf.Pi + (step * i) + step / 2f;
			Control divider = _dividerPacked.Instantiate<Control>();
			_emoteContainer.AddChild(divider);

			// Place at pivot
			divider.GlobalPosition = _emotePivot.GlobalPosition;
			divider.Rotation = angle;
		}
	}

	public override void _Input(InputEvent @event)
	{
		if (@event.IsActionPressed("ui_accept") || @event.IsActionPressed("lmb"))
		{
			if (!EmoteWheelActive) return;
			if (!_hoveringClose)
			{
				string selected = GetSelectedEmoteName();
				CoreUIRoot.Singleton.Root.Players.LocalPlayer.PlayEmote(selected);
			}
			CloseEmoteWheel();
			GetViewport().SetInputAsHandled(); // GSB: the click chose an emote, it must not fire the gun too
			return;
		}
		if (@event.IsActionPressed("toggle_emote"))
		{
			if (!CoreUIRoot.Singleton.Root.Input.IsGameFocused && !EmoteWheelActive) return;
			if (!EmoteWheelActive && CoreUIRoot.Singleton.Root.Input.IsPromptKey(@event)) return;
			ToggleEmoteWheel();
		}
		base._Input(@event);
	}

	// Add emote at _emoteTarget's global position
	private void AddEmoteAtTarget(string emoteName)
	{
		UIEmoteItem emoteItem = _emoteItemPacked.Instantiate<UIEmoteItem>();
		emoteItem.EmoteName = emoteName;
		_emoteContainer.AddChild(emoteItem);
		emoteItem.GlobalPosition = _emoteTarget.GlobalPosition;
		_keyToItem[emoteName] = emoteItem;
	}

	private float GetCursorAngle()
	{
		Vector2 dir = GetGlobalMousePosition() - _emotePivot.GlobalPosition;
		float angle = Mathf.Atan2(dir.Y, dir.X);
		return angle;
	}

	private int GetSelectedEmoteIndex()
	{
		int count = _names.Length;

		float angle = GetCursorAngle();

		// Rotate towards the first divider (bottom rightmost corner)
		// Half of an interior angle of a regular polygon with `count` sides
		angle -= (count - 2) * (Mathf.Pi / 2f) / count;

		if (angle < 0)
			angle += Mathf.Tau;

		float step = Mathf.Tau / count;

		int index = Mathf.FloorToInt(angle / step);
		return Mathf.Clamp(index, 0, count - 1);
	}

	private string GetSelectedEmoteName()
	{
		int index = GetSelectedEmoteIndex();
		return _names[index];
	}

	private UIEmoteItem? GetSelectedEmoteItem()
	{
		string name = GetSelectedEmoteName();
		if (_keyToItem.TryGetValue(name, out UIEmoteItem? item))
		{
			return item;
		}
		return null;
	}

	public override void _Process(double delta)
	{
		if (!EmoteWheelActive) { return; }
		float angle = GetCursorAngle();

		_emoteCursor.Rotation = angle;

		UIEmoteItem? item = GetSelectedEmoteItem();

		if (item != null && item != _oldItem)
		{
			_oldItem?.IsActive = false;
			if (!_hoveringClose)
			{
				item.IsActive = true;
				_oldItem = item;
			}
			else
			{
				_oldItem = null;
			}
		}
	}
}
