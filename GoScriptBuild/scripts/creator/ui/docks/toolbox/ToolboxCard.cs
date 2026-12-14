// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Datamodel.Creator;
using GoScriptBuild.Datamodel.Resources;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using GoScriptBuild.Shared.AssetLoaders;
using GoScriptBuild.Utils;
using Mesh = GoScriptBuild.Datamodel.Mesh;

namespace GoScriptBuild.Creator.UI;

public partial class ToolboxCard : Button
{
	[Export] private TextureRect _thumbnailRect = null!;
	[Export] private Label _nameLabel = null!;
	[Export] private Label _byLabel = null!;
	[Export] private Control _audioPreView = null!;
	[Export] private BaseButton _playButton = null!;

	private AudioStreamPlayer? _previewSound;

	public APILibraryItem ItemData;
	public LibraryQueryTypeEnum ItemType;
	/// <summary>Asset type reported by the site (shirt, pants, hat, model, audio...).</summary>
	public string SourceAssetType = "";
	public Toolbox ToolboxParent = null!;

	public override void _Ready()
	{
		if (ItemType == LibraryQueryTypeEnum.Audio)
		{
			_audioPreView.Visible = true;
			_thumbnailRect.Texture = GD.Load<Texture2D>("res://assets/textures/creator/toolbox/Sound.svg");
		}
		else
		{
			_audioPreView.Visible = false;
			// The site sends an absolute URL now, but older answers may be relative.
			string url = ItemData.ThumbnailUrl ?? "";
			if (url.Length > 0 && !url.StartsWith("http", System.StringComparison.Ordinal))
			{
				url = BrandConfig.MainEndpoint.TrimEnd('/') + "/" + url.TrimStart('/');
			}
			if (url.Length > 0)
			{
				WebAssetLoader.Singleton.GetResource(new() { URL = url }, r =>
				{
					if (IsInstanceValid(this)) _thumbnailRect.Texture = (Texture2D)r;
				});
			}
		}
		_nameLabel.Text = ItemData.Name;
		_byLabel.Text = "By " + ItemData.CreatorName + (ItemData.PriceBucks is > 0 ? $" · {ItemData.PriceBucks} Bucks" : "");

		_playButton.Toggled += OnPlayToggled;

		base._Ready();
	}

	public override void _GuiInput(InputEvent @event)
	{
		// Right click menu
		if (@event is InputEventMouseButton btn && btn.Pressed && btn.ButtonIndex == MouseButton.Right)
		{
			ToolboxItemContextMenu menu = new() { ItemData = ItemData, ItemType = ItemType, ParentCard = this };
			AddChild(menu);
			menu.PopupAtCursor();
		}
		base._GuiInput(@event);
	}

	private void OnPlayToggled(bool toggledOn)
	{
		if (toggledOn)
		{
			if (_previewSound == null)
			{
				_previewSound = new();

				_previewSound.Finished += () =>
				{
					_playButton.SetPressedNoSignal(false);
				};

				AddChild(_previewSound);
			}
			AssetLoader.Singleton.GetResource(new() { ID = ItemData.ID, Type = ResourceType.Audio }, r =>
			{
				_previewSound.Stream = (AudioStream)r;

				if (ToolboxParent.SoundPreviewingCard != null && IsInstanceValid(ToolboxParent.SoundPreviewingCard) && ToolboxParent.SoundPreviewingCard != this)
				{
					ToolboxParent.SoundPreviewingCard.StopSoundPreview();
				}

				ToolboxParent.SoundPreviewingCard = this;
				_previewSound.Play();
			});
		}
		else
		{
			_previewSound?.Stop();
		}
	}

	public void StopSoundPreview()
	{
		_playButton.SetPressedNoSignal(false);
		ToolboxParent.SoundPreviewingCard = null;
		_previewSound?.Stop();
	}

	public override async void _Pressed()
	{
		if (World.Current == null) { CreatorService.Interface.StatusBar?.SetStatus("No game opened, did not insert"); return; }
		World root = World.Current;
		string nameToUse = ItemData.Name.ToPascalCase().RemoveSymbols();

		switch (ItemType)
		{
			case LibraryQueryTypeEnum.Model:
				{
					Instance? i;
					try { i = await root.Insert.CreatorImportWebModel((int)ItemData.ID, nameToUse); }
					catch (System.Exception ex)
					{
						CreatorService.Interface.StatusBar?.SetStatus($"Model import failed ({ex.GetType().Name})");
						return;
					}
					if (World.Current != root) return;
					if (i != null)
					{
						i.Parent = root.Environment;
						root.CreatorContext.Selections.SelectOnly(i);

						if (i is Dynamic dyn)
						{
							dyn.Position = root.CreatorContext.Freelook.GetPlacementPosition();
						}
					}
					root.LinkedSession?.RescanFolder();
					break;
				}
			case LibraryQueryTypeEnum.Mesh:
				{
					Mesh mesh = root.New<Mesh>();
					mesh.Name = nameToUse;
					mesh.Parent = root.Environment;
					GSBMeshAsset asset = root.New<GSBMeshAsset>();
					asset.AssetID = ItemData.ID;
					mesh.Asset = asset;
					mesh.Position = root.CreatorContext.Freelook.GetPlacementPosition();
					root.CreatorContext.Selections.SelectOnly(mesh);
					break;
				}
			case LibraryQueryTypeEnum.Audio:
				{
					Sound sound = root.New<Sound>();
					sound.Name = nameToUse;
					sound.Parent = root.Environment;
					GSBAudioAsset asset = root.New<GSBAudioAsset>();
					asset.AudioID = ItemData.ID;
					sound.Audio = asset;
					sound.Position = root.CreatorContext.Freelook.GetPlacementPosition();
					root.CreatorContext.Selections.SelectOnly(sound);
					break;
				}
			case LibraryQueryTypeEnum.Image:
				{
					Image3D img = root.New<Image3D>();
					img.Name = nameToUse;
					img.Parent = root.Environment;
					GSBImageAsset asset = root.New<GSBImageAsset>();
					asset.ImageID = ItemData.ID;
					img.Image = asset;
					img.Position = root.CreatorContext.Freelook.GetPlacementPosition();
					root.CreatorContext.Selections.SelectOnly(img);
					break;
				}
			case LibraryQueryTypeEnum.Shirt:
			case LibraryQueryTypeEnum.Pants:
			case LibraryQueryTypeEnum.Hat:
				{
					GoScriptBuildModel? target = null;
					foreach (Instance selected in root.CreatorContext.Selections.SelectedInstances)
					{
						target = selected as GoScriptBuildModel ?? (selected as NPC)?.Character as GoScriptBuildModel
							?? selected.Parent as GoScriptBuildModel;
						if (target != null) break;
					}
					// A hat is a small accessory, not a body. With no character selected it goes
					// into the world on its own, so the Crown no longer spawns a whole mannequin.
					if (ItemType == LibraryQueryTypeEnum.Hat && target == null)
					{
						Accessory accessory = root.Insert.CreateAccessory((int)ItemData.ID, nameToUse, "hat");
						accessory.Parent = root.Environment;
						accessory.Position = root.CreatorContext.Freelook.GetPlacementPosition();
						root.CreatorContext.Selections.SelectOnly(accessory);
						break;
					}
					if (target == null)
					{
						target = root.Insert.DefaultCharacter();
						target.Name = "Mannequin";
						target.Parent = root.Environment;
						target.Position = root.CreatorContext.Freelook.GetPlacementPosition();
					}
					if (ItemType == LibraryQueryTypeEnum.Hat)
						root.Insert.CreateAccessory((int)ItemData.ID, nameToUse, "hat").Parent = target;
					else
					{
						var image = root.New<GSBImageAsset>();
						image.ImageID = ItemData.ID;
						var clothing = root.New<Clothing>();
						clothing.Name = nameToUse;
						clothing.Type = ItemType == LibraryQueryTypeEnum.Pants ? Clothing.ClothingType.Pants : Clothing.ClothingType.Shirt;
						clothing.Image = image;
						clothing.Parent = target;
					}
					root.CreatorContext.Selections.SelectOnly(target);
					break;
				}
			case LibraryQueryTypeEnum.Addon:
				CreatorService.Interface.StatusBar?.SetStatus($"Animation \"{ItemData.Name}\" ({ItemData.ID}) is ready in the Animation Browser");
				break;
		}

		base._Pressed();
	}
}
