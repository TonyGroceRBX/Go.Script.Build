// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel.Creator;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;

namespace GoScriptBuild.Creator.UI;

/// <summary>
/// Toolbox for the Creator. It reads the Go.Script.Build() website library, so the
/// same models, meshes, images, sounds, animations and clothing that players see on
/// the site can be dropped into an open world.
/// </summary>
public sealed partial class Toolbox : Control
{
	private const string ToolboxCardPath = "res://scenes/creator/docks/toolbox/toolbox_card.tscn";

	/// <summary>One toolbox tab. The label is what the Creator shows.</summary>
	private static readonly (string Label, LibraryQueryTypeEnum Type)[] Tabs =
	[
		("Models", LibraryQueryTypeEnum.Model),
		("Meshes", LibraryQueryTypeEnum.Mesh),
		("Images", LibraryQueryTypeEnum.Image),
		("Sounds", LibraryQueryTypeEnum.Audio),
		("Animations", LibraryQueryTypeEnum.Addon),
		("Shirts", LibraryQueryTypeEnum.Shirt),
		("Pants", LibraryQueryTypeEnum.Pants),
		("Hats", LibraryQueryTypeEnum.Hat),
	];

	[Export] private TabBar _typeTabs = null!;
	[Export] private CheckButton _mineOnly = null!;
	[Export] private LineEdit _searchEdit = null!;
	[Export] private Control _resultsContainer = null!;
	[Export] private Button _pagNavPrev = null!;
	[Export] private Label _pagNavLabel = null!;
	[Export] private Button _pagNavNext = null!;
	[Export] private Label _statusLabel = null!;
	[Export] private Control _loaderView = null!;
	[Export] private Control _noResultView = null!;

	public LibraryQueryTypeEnum QueryType = LibraryQueryTypeEnum.Model;
	public int CurrentPage = 1;
	public int MaxPage = 1;
	public string SearchQuery = "";
	public bool ShowOnlyMine;
	public ToolboxCard? SoundPreviewingCard;

	private int _generation;

	public override void _Ready()
	{
		base._Ready();

		BindNodes();
		if (_typeTabs == null || _searchEdit == null || _resultsContainer == null)
		{
			GSB.PrintErr("Toolbox scene is missing a required node. The website library cannot load.");
			return;
		}

		BuildTabs();

		_searchEdit.TextSubmitted += (_) => OnSearch();
		_searchEdit.FocusExited += OnSearch;
		_typeTabs.TabChanged += OnTabChanged;
		if (_mineOnly != null) _mineOnly.Toggled += OnMineToggled;

		// Sounds tab: share a sound file. Once the site approves it, it is in everyone's toolbox.
		_uploadSound = GoScriptBuild.Audio.SoundUpload.Attach(this, _mineOnly, SetStatus);

		if (_pagNavPrev != null) _pagNavPrev.Pressed += OnPrevious;
		if (_pagNavNext != null) _pagNavNext.Pressed += OnNext;

		// The welcome screen has no project to insert library items into.
		CreatorService.SessionReady += OnSessionReady;
		if (CreatorService.CurrentSession != null) Refresh();
	}

	private void OnSessionReady(CreatorSession session) => Refresh();

	public override void _ExitTree()
	{
		CreatorService.SessionReady -= OnSessionReady;
		base._ExitTree();
	}

	  	/// <summary>
  	/// Binds every child by path. The scene also stores these paths, but a renamed
  	/// node or an older cached scene must not crash the dock.
  	/// </summary>
  	private void BindNodes()
  	{
  		_typeTabs ??= GetNodeOrNull<TabBar>("Container/Options/Tabs");
  		_mineOnly ??= GetNodeOrNull<CheckButton>("Container/Options/MineOnly");
  		_searchEdit ??= GetNodeOrNull<LineEdit>("Container/Search");
  		_resultsContainer ??= GetNodeOrNull<Control>("Container/Control/ScrollContainer/MarginContainer/Results");
  		_pagNavPrev ??= GetNodeOrNull<Button>("Container/Pagination/Previous");
  		_pagNavLabel ??= GetNodeOrNull<Label>("Container/Pagination/Label");
  		_pagNavNext ??= GetNodeOrNull<Button>("Container/Pagination/Next");
  		_statusLabel ??= GetNodeOrNull<Label>("Container/Status");
  		_loaderView ??= GetNodeOrNull<Control>("Container/Control/Loader");
  		_noResultView ??= GetNodeOrNull<Control>("Container/Control/NoResultView");
  	}

  	private void BuildTabs()
	{
		_typeTabs.ClearTabs();
		foreach ((string label, _) in Tabs)
		{
			_typeTabs.AddTab(label);
		}
		_typeTabs.CurrentTab = 0;
	}

	private void UpdateNavLabel()
	{
		if (_pagNavLabel != null) _pagNavLabel.Text = $"Page {CurrentPage} of {MaxPage}";
	}

	private void SetStatus(string text)
	{
		if (_statusLabel != null) _statusLabel.Text = text;
	}

	private void SetLoaderVisible(bool visible)
	{
		if (_loaderView != null) _loaderView.Visible = visible;
	}

	private void OnNext()
	{
		if (CurrentPage >= MaxPage) return;
		CurrentPage++;
		Refresh();
	}

	private void OnPrevious()
	{
		if (CurrentPage <= 1) return;
		CurrentPage--;
		Refresh();
	}

	private void OnSearch()
	{
		string text = _searchEdit.Text.Trim();
		if (SearchQuery == text) return;
		SearchQuery = text;
		CurrentPage = 1;
		Refresh();
	}

	private void OnTabChanged(long idx)
	{
		QueryType = idx >= 0 && idx < Tabs.Length ? Tabs[idx].Type : LibraryQueryTypeEnum.Model;
		if (_uploadSound != null) _uploadSound.Visible = QueryType == LibraryQueryTypeEnum.Audio;
		CurrentPage = 1;
		Refresh();
	}

	private Button? _uploadSound;
	private void OnMineToggled(bool toggledOn)
	{
		ShowOnlyMine = toggledOn;
		CurrentPage = 1;
		Refresh();
	}

	public void Refresh()
	{
		Clear();
		_ = ListItems();
	}

	public void Clear()
	{
		foreach (Node item in _resultsContainer.GetChildren())
		{
			item.QueueFree();
		}
	}

	private async System.Threading.Tasks.Task ListItems()
	{
		// A fast tab click must not let an older answer overwrite a newer one.
		int generation = ++_generation;

		SetLoaderVisible(true);
		if (_noResultView != null) _noResultView.Visible = false;
		if (_pagNavNext != null) _pagNavNext.Disabled = true;
		if (_pagNavPrev != null) _pagNavPrev.Disabled = true;
		SetStatus($"Loading {Tabs[Mathf.Max(0, _typeTabs.CurrentTab)].Label.ToLowerInvariant()} from goscriptbuild.com...");

		try
		{
			APILibraryResponse res = await GoScriptBuildAPI.GetLibrary(QueryType, CurrentPage, SearchQuery, ShowOnlyMine);
			if (!IsInstanceValid(this) || generation != _generation) return;

			MaxPage = Mathf.Max(1, res.Meta.LastPage);
			if (_pagNavPrev != null) _pagNavPrev.Disabled = CurrentPage <= 1;
			if (_pagNavNext != null) _pagNavNext.Disabled = CurrentPage >= MaxPage;
			if (_noResultView != null) _noResultView.Visible = res.Data == null || res.Data.Length == 0;

			if (res.Data != null)
			{
				foreach (APILibraryItem item in res.Data)
				{
					ToolboxCard card = Globals.CreateInstanceFromScene<ToolboxCard>(ToolboxCardPath);
					card.ItemData = item;
					card.ItemType = QueryType;
					card.SourceAssetType = item.AssetType;
					card.ToolboxParent = this;
					_resultsContainer.AddChild(card);
				}
			}

			int count = res.Data?.Length ?? 0;
			SetStatus(count == 0
				? (ShowOnlyMine ? "Nothing here yet. Publish a model from the Publish menu." : "No items found.")
				: $"{count} item{(count == 1 ? "" : "s")} from the website" + (ShowOnlyMine ? " (yours)" : ""));
			UpdateNavLabel();
		}
		catch (System.Exception ex)
		{
			GSB.PrintErr(ex);
			if (!IsInstanceValid(this) || generation != _generation) return;
			SetStatus("Could not reach the website library. Check your connection.");
			if (_noResultView != null) _noResultView.Visible = true;
		}
		finally
		{
			if (IsInstanceValid(this) && generation == _generation)
			{
				SetLoaderVisible(false);
			}
		}
	}
}
