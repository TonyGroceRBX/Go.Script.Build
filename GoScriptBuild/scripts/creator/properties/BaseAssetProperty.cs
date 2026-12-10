// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Creator;
using GoScriptBuild.Datamodel.Creator;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Datamodel.Resources;
using GoScriptBuild.Shared;
using System;
using System.IO;
using System.Reflection;

namespace GoScriptBuild.Creator.Properties;

public sealed partial class BaseAssetProperty : Control, IProperty<BaseAsset?>
{
	private BaseAsset? _value;

	public BaseAsset? Value
	{
		get => _value;
		set
		{
			_value = value;
			Refresh();
		}
	}

	public Type PropertyType { get; set; } = null!;

	public event Action<object?>? ValueChanged;

	public object? GetValue()
	{
		return Value;
	}

	public void SetValue(object? value)
	{
		Value = (BaseAsset?)value;
	}

	private Control _propertyLayout = null!;
	private FoldableContainer _foldable = null!;
	private MenuButton _addMenu = null!;
	private Button _removeButton = null!;
	private PopupMenu _addMenuPopup = null!;

	public void Refresh()
	{
		ClearProperty();
		BaseAsset? baseAsset = Value;

		if (baseAsset != null)
		{
			_addMenu.Visible = false;
			_foldable.Visible = true;

			_foldable.Title = baseAsset.ClassName;
			if (baseAsset is ResourceAsset resourceAsset && baseAsset.Root.SessionType == World.SessionTypeEnum.Creator)
			{
				Button chooseLocalFile = new() { Text = "Choose Local File" };
				chooseLocalFile.Pressed += () => ChooseLocalFile(resourceAsset);
				_propertyLayout.AddChild(chooseLocalFile);
			}

			Type typeToLoad = baseAsset.GetType();

			// TODO: Kinda hardcoded, we should look into this
			if (baseAsset is AudioAsset)
			{
				typeToLoad = typeof(AudioAsset);
			}

			IPropertySubview? subview = Globals.LoadSubviewProperty(typeToLoad);
			if (subview != null)
			{
				subview.TargetObject = baseAsset;
				_propertyLayout.AddChild((Node)subview);
			}

			foreach (PropertyInfo property in baseAsset.GetEditableProperties())
			{
				_propertyLayout.AddChild(UI.Properties.CreatePropertyControl([baseAsset], property));
			}
		}
		else
		{
			_addMenu.Visible = true;
			_foldable.Visible = false;
		}
	}

	private static void ChooseLocalFile(ResourceAsset asset)
	{
		string[] filters = asset switch
		{
			AudioAsset => ["*.mp3,*.ogg,*.wav;Audio Files"],
			MeshAnimationAsset or MeshAsset => ["*.glb,*.gltf;3D Mesh Files"],
			ImageAsset => ["*.png,*.jpg,*.jpeg,*.webp;Image Files"],
			_ => ["*.mp3,*.ogg,*.wav,*.glb,*.gltf,*.png,*.jpg,*.jpeg,*.webp;Supported Asset Files"]
		};

		CreatorService.Interface.PromptFileSelect(new FileSelectPromptPayload
		{
			Title = "Choose Local Asset",
			CurrentDirectory = asset.Root.LinkedSession.ProjectFolderPath,
			DialogMode = DisplayServer.FileDialogMode.OpenFile,
			Filters = filters
		}, paths =>
		{
			if (paths.Length == 0 || !File.Exists(paths[0])) return;
			string projectRoot = asset.Root.LinkedSession.ProjectFolderPath;
			string assetDirectory = Path.Combine(projectRoot, "assets", "local");
			Directory.CreateDirectory(assetDirectory);
			string fileName = Guid.NewGuid().ToString("N") + Path.GetExtension(paths[0]).ToLowerInvariant();
			string destination = Path.Combine(assetDirectory, fileName);
			File.Copy(paths[0], destination);
			asset.LocalFilePath = Path.GetRelativePath(projectRoot, destination).Replace('\\', '/');
			asset.Root.LinkedSession.QueueRescanFolder();
		});
	}

	private void ClearProperty()
	{
		foreach (Node item in _propertyLayout.GetChildren())
		{
			item.QueueFree();
		}
	}

	private void RemoveBaseAsset()
	{
		ValueChanged?.Invoke(null);
	}

	private void ListAddMenu()
	{
		Type baseType = PropertyType;

		var derivedTypes = BaseAsset.GetAllDerivedTypesOf(baseType);

		int i = 0;

		foreach (Type t in derivedTypes)
		{
			_addMenuPopup.AddIconItem(Globals.LoadIcon(t.Name), t.Name, i);
			_addMenuPopup.SetItemIconMaxWidth(i, 16);
			i++;
		}
	}

	public override void _Ready()
	{
		_propertyLayout = GetNode<Control>("Foldable/Layout/Properties");
		_removeButton = GetNode<Button>("Foldable/Layout/RemoveButton");
		_addMenu = GetNode<MenuButton>("AddMenu");
		_foldable = GetNode<FoldableContainer>("Foldable");
		_foldable.Folded = true;
		_removeButton.Pressed += RemoveBaseAsset;
		_addMenuPopup = _addMenu.GetPopup();
		_addMenuPopup.IndexPressed += AddMenuPressed;

		ListAddMenu();

		Refresh();
	}

	private void AddMenuPressed(long index)
	{
		string typeName = _addMenuPopup.GetItemText((int)index);
		BaseAsset? asset = (BaseAsset?)Globals.LoadNetworkedObject(typeName);
		ValueChanged?.Invoke(asset);
	}
}
