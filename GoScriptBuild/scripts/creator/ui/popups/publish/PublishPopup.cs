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
	private int _targetID = 0;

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
		_publishButton.Pressed += OnPublish;
		_cancelButton.Pressed += QueueFree;

		if (PublishType == PublishTypeEnum.Project)
		{
			ListPublishedWorlds();
			AddListingDetailsButton();
		}
	}

	/// <summary>File &gt; Publish now holds the listing form that used to be a side dock.</summary>
	private void AddListingDetailsButton()
	{
		if (_cancelButton.GetParent() is not Node row) return;
		Button details = new() { Text = "Listing details", TooltipText = "Server address, genre, player limit and thumbnail" };
		row.AddChild(details);
		details.Pressed += OpenListingDetails;
	}

	private void OpenListingDetails()
	{
		Window window = new()
		{
			Title = "Publish Listing", Exclusive = true, Transient = true,
			Size = new Vector2I(560, 660), MinSize = new Vector2I(460, 480)
		};
		window.CloseRequested += window.QueueFree;
		AddChild(window);
		WebPublishUi ui = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
		window.AddChild(ui);
		ui.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		ui.Modulate = new Color(1, 1, 1, 0);
		Tween fade = ui.CreateTween();
		fade.TweenProperty(ui, "modulate:a", 1f, 0.18);
		window.PopupCentered();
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
		_itemNameLabel.Text = item.Name;
		_itemCreatedAtLabel.Text = item.CreatedAt.ToLongDateString();
		_itemLastUpdatedLabel.Text = item.UpdatedAt.Humanize();

		WebAssetLoader.Singleton.GetResource(new() { URL = item.IconUrl }, r =>
		{
			_itemIconRect.Texture = (Texture2D)r;
		});
	}

	private async void ListPublishedWorlds()
	{
		_loadingView.Visible = true;

		CreatorPlaceItem[] items = await GoScriptBuildCreatorAPI.GetPublishedWorlds();

		_loadingView.Visible = false;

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

	private async void OnCreateNew()
	{
		Publish();
	}

	private async void Publish(int id = 0)
	{
		QueueFree();
		if (Target is World game)
		{
			await PublishManager.PublishProject(game.LinkedSession.ProjectFolderPath, id);
		}
		else
		{
			await PublishManager.PublishModel(Target, id);
		}
	}

	public enum PublishTypeEnum
	{
		Project,
		Model
	}
}
