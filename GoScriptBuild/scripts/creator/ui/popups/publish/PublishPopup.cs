// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Humanizer;
using GoScriptBuild.Creator.Managers;
using GoScriptBuild.Creator.UI.Components;
using GoScriptBuild.Creator.Utils;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using GoScriptBuild.Shared.AssetLoaders;

namespace GoScriptBuild.Creator.UI.Popups;

public partial class PublishPopup : PopupWindowBase
{
	private const string PublishPlaceItemPopup = "res://scenes/creator/popups/publish/components/publish_place_item.tscn";
	[Export] private Control _listContainer = null!;
	[Export] private Control _itemInfoView = null!;
	[Export] private Label _itemNameLabel = null!;
	[Export] private Label _itemLastUpdatedLabel = null!;
	[Export] private Label _itemCreatedAtLabel = null!;
	[Export] private TextureRect _itemIconRect = null!;
	[Export] private Control _loadingView = null!;
	[Export] private Button _newButton = null!;
	[Export] private Button _cancelButton = null!;
	[Export] private Button _publishButton = null!;
	private ButtonGroup _itemItemGroup = new();
	private Label _statusLabel = null!;
	private int _targetID = 0;
	private string _targetName = "";

	public PublishTypeEnum PublishType;
	public Instance Target = null!;

	public override void _Ready()
	{
		base._Ready();
		PublishType = (Target is World) ? PublishTypeEnum.Project : PublishTypeEnum.Model;
		Title = "Publish " + PublishType.ToString();

		_itemInfoView.Visible = false;
		_itemItemGroup.Pressed += OnPlaceItemPressed;
		_newButton.Pressed += OnCreateNew;
		_cancelButton.Pressed += QueueFree;

		_statusLabel = new Label { Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart };
		_listContainer.AddChild(_statusLabel);

		if (PublishType == PublishTypeEnum.Project)
		{
			// A world on the website is a listing: metadata only, the world files stay on
			// the creator's own server. Publish opens the listing form instead of packing.
			_publishButton.Text = "Publish listing...";
			_publishButton.Pressed += () => OpenListingDetails(_targetID, _targetName);
			ListPublishedWorlds();
		}
		else
		{
			_publishButton.Pressed += OnPublish;
		}
	}

	/// <summary>File &gt; Publish opens the listing form that used to be a side dock.</summary>
	public void OpenListingDetails(int placeID = 0, string title = "")
	{
		Window window = new()
		{
			// Not exclusive: a form that fails to load must never block the editor or its
			// own close button. Esc and the Close button inside the form both free it.
			Title = "Publish Listing", Exclusive = false, Transient = false,
			Size = new Vector2I(560, 660), MinSize = new Vector2I(460, 480)
		};
		window.CloseRequested += window.QueueFree;
		AddChild(window);
		WebPublishUi ui = new()
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			PrefillPlaceId = placeID > 0 ? placeID.ToString() : "",
			PrefillTitle = title,
		};
		ui.ListingPublished += ReloadWorlds;
		window.AddChild(ui);
		ui.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		ui.Modulate = new Color(1, 1, 1, 0);
		Tween fade = ui.CreateTween();
		fade.TweenProperty(ui, "modulate:a", 1f, 0.18);
		// The window is native (embed_subwindows=false), so it takes its size from the
		// content minimum. Pass the size too, so the form can never open 1 px tall.
		window.Size = window.Size;
		window.PopupCentered(window.Size);
	}

	private void OnPublish()
	{
		Publish(_targetID);
	}

	private void OnPlaceItemPressed(BaseButton button)
	{
		if (button is PublishPlaceItemUI item)
		{
			ShowPlaceInfo(item.Target);
		}
	}

	private void ShowPlaceInfo(CreatorPlaceItem item)
	{
		_itemInfoView.Visible = true;
		_targetID = item.Id;
		_targetName = item.Name;
		_itemNameLabel.Text = item.Name;
		_itemCreatedAtLabel.Text = item.CreatedAt.ToLongDateString();
		_itemLastUpdatedLabel.Text = item.UpdatedAt?.Humanize() ?? "Not updated yet";

		if (string.IsNullOrEmpty(item.IconUrl)) return;
		WebAssetLoader.Singleton.GetResource(new() { URL = item.IconUrl }, r =>
		{
			if (!IsInstanceValid(this)) return;
			_itemIconRect.Texture = (Texture2D)r;
		});
	}

	/// <summary>Drops the old cards and loads the list again after a publish.</summary>
	private void ReloadWorlds()
	{
		foreach (Node child in _listContainer.GetChildren())
		{
			if (child is PublishPlaceItemUI card) card.Free();
		}
		_itemInfoView.Visible = false;
		_targetID = 0;
		_targetName = "";
		ListPublishedWorlds();
	}

	private async void ListPublishedWorlds()
	{
		_loadingView.Visible = true;
		_statusLabel.Visible = false;

		if (!GoScriptBuildCreatorAPI.IsUserAuthenticated)
		{
			_loadingView.Visible = false;
			_statusLabel.Visible = true;
			_statusLabel.Text = "Sign in with the Account panel to see your published listings.";
			return;
		}

		CreatorPlaceItem[] items = await GoScriptBuildCreatorAPI.GetPublishedWorlds();
		if (!IsInstanceValid(this)) return;

		_loadingView.Visible = false;

		if (items.Length == 0)
		{
			_statusLabel.Visible = true;
			_statusLabel.Text = "No published places yet. Press Publish listing... to create one.";
			return;
		}

		bool isFirst = true;

		foreach (CreatorPlaceItem item in items)
		{
			PublishPlaceItemUI card = Globals.CreateInstanceFromScene<PublishPlaceItemUI>(PublishPlaceItemPopup);
			card.Target = item;
			card.ButtonGroup = _itemItemGroup;
			_listContainer.AddChild(card);
			if (isFirst)
			{
				isFirst = false;
				card.ButtonPressed = true;
			}
		}
	}

	private void OnCreateNew()
	{
		if (PublishType == PublishTypeEnum.Project)
		{
			OpenListingDetails();
			return;
		}
		Publish();
	}

	private bool _publishing;

	private async void Publish(int id = 0)
	{
		if (_publishing) return;
		_publishing = true;
		_publishButton.Disabled = true;
		try
		{
			if (Target is World game)
			{
				await PublishManager.PublishProject(game.LinkedSession.ProjectFolderPath, id);
			}
			else
			{
				await PublishManager.PublishModel(Target, id);
			}
		}
		finally
		{
			// Free the popup only after the upload ends, so the window cannot block the editor.
			_publishing = false;
			if (IsInstanceValid(this)) QueueFree();
		}
	}

	public enum PublishTypeEnum
	{
		Project,
		Model
	}
}
