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
	private WebPublishUi? _form;
	private bool _firstListLoad = true;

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
		GoScriptBuild.Look.GsbLook.Primary(_publishButton);

		_statusLabel = new Label { Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart };
		_listContainer.AddChild(_statusLabel);

		if (PublishType == PublishTypeEnum.Project)
		{
			// A world on the website is a listing. One window: saved listings on the left,
			// the listing form on the right (it used to open in a second, empty window).
			Size = (Vector2I)(new Vector2(980, 680) * ContentScaleFactor);
			MinSize = (Vector2I)(new Vector2(780, 520) * ContentScaleFactor);
			GetNode<Control>("HBoxContainer/Control").Visible = false;
			_form = new WebPublishUi
			{
				World = Target as World,
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
				SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			};
			_form.ListingPublished += ReloadWorlds;
			_form.Cancelled += QueueFree;
			var formMargin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
			foreach (string side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
				formMargin.AddThemeConstantOverride(side, 16);
			formMargin.AddChild(_form);
			GetNode("HBoxContainer").AddChild(formMargin);
			_newButton.Text = "New listing";
			GetNode<Control>("HBoxContainer/Panel").CustomMinimumSize = new Vector2(260, 0);
			var listHeading = new Label { Text = "YOUR LISTINGS" };
			listHeading.AddThemeColorOverride("font_color", new Color("76C3FF"));
			listHeading.AddThemeFontSizeOverride("font_size", 13);
			Node leftColumn = GetNode("HBoxContainer/Panel/Control2/VBoxContainer");
			leftColumn.AddChild(listHeading);
			leftColumn.MoveChild(listHeading, 0);
			_form.StartNew();
			ListPublishedWorlds();
		}
		else
		{
			_publishButton.Pressed += OnPublish;
		}
	}

	private void OnPublish()
	{
		Publish(_targetID);
	}

	private void OnPlaceItemPressed(BaseButton button)
	{
		if (button is not PublishPlaceItemUI item) return;
		if (_form != null) _form.LoadListing(item.Target);
		else ShowPlaceInfo(item.Target);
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
			_statusLabel.Text = _form != null
				? "No listings yet. Fill in the form to publish your first one."
				: "No published places yet. Press Create New to publish one.";
			return;
		}

		bool isFirst = true;
		string projectName = (Target as World)?.LinkedSession?.Metadata.ProjectName ?? "";

		foreach (CreatorPlaceItem item in items)
		{
			PublishPlaceItemUI card = Globals.CreateInstanceFromScene<PublishPlaceItemUI>(PublishPlaceItemPopup);
			card.Target = item;
			card.ButtonGroup = _itemItemGroup;
			_listContainer.AddChild(card);
			if (_form == null)
			{
				if (isFirst)
				{
					isFirst = false;
					card.ButtonPressed = true;
				}
			}
			else if (_form.PlaceId > 0 && item.Id == _form.PlaceId)
			{
				// After a publish: mark the listing being edited without reloading the form.
				card.SetPressedNoSignal(true);
			}
			else if (_firstListLoad && _form.PlaceId == 0 && isFirst
				&& string.Equals(item.Name, projectName, System.StringComparison.OrdinalIgnoreCase))
			{
				// This world was listed before under the same name: open that listing to update it.
				// Never pick a listing otherwise, so a new world cannot overwrite an old listing.
				isFirst = false;
				card.ButtonPressed = true;
			}
		}
		_firstListLoad = false;
	}

	private void OnCreateNew()
	{
		if (_form != null)
		{
			_itemItemGroup.GetPressedButton()?.SetPressedNoSignal(false);
			_form.StartNew();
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
