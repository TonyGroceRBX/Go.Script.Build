// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Creator.Managers;
using GoScriptBuild.Creator.Utils;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Datamodel.Creator;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using GoScriptBuild.Shared.AssetLoaders;
using GoScriptBuild.Utils;
using System;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;
using HttpClient = System.Net.Http.HttpClient;

namespace GoScriptBuild.Creator.UI.Popups;

/// <summary>
/// The listing form in File > Publish. It fills itself in from the open world (title, port,
/// players and a picture of the world view) or from the saved listing picked on the left.
/// Only listing details and an optional picture are sent; the world file is uploaded only
/// for GoScriptBuild hosting.
/// </summary>
public partial class WebPublishUi : VBoxContainer
{
	// Website palette (gsb-web src/index.css, dark theme).
	private static readonly Color BlueLight = new("76C3FF");
	private static readonly Color Orange = new("D87012");
	private static readonly Color OrangeHover = new("EC882A");
	private static readonly Color OrangePressed = new("BE681E");
	private static readonly Color Muted = new("9EB4D0");
	private static readonly Color Danger = new("F87171");
	private static readonly Color Success = new("4ADE80");
	private static readonly Color CardColor = new("112540");
	private static readonly Color BorderColor = new("2A4A72");

	// The genres the website's world filter offers.
	private static readonly string[] Genres = ["All", "Arena", "Obby", "Tycoon", "Creative", "Adventure", "Horror", "Fighting", "RPG", "Roleplay", "Shooter", "Simulator", "Hangout"];

	private Label _heading = null!;
	private LineEdit _title = null!;
	private TextEdit _description = null!;
	private OptionButton _genre = null!;
	private SpinBox _maxPlayers = null!;
	private TextureRect _picture = null!;
	private Label _pictureNote = null!;
	private CheckBox _includePicture = null!;
	private CheckBox _ownServer = null!;
	private CheckBox _hosting = null!;
	private CheckBox _autofill = null!;
	private LineEdit _address = null!;
	private SpinBox _port = null!;
	private Control _ownServerFields = null!;
	private Label _hostingNote = null!;
	private Label _status = null!;
	private LinkButton _viewLink = null!;
	private Button _publish = null!;

	private byte[]? _pictureBytes;
	private int _formGeneration;
	private bool _publishing;

	/// <summary>The world being published: its name and view fill the form.</summary>
	public World? World;

	/// <summary>The saved listing being edited, or 0 for a new listing.</summary>
	public int PlaceId { get; private set; }

	/// <summary>Raised after the site accepted the listing, so the list can refresh.</summary>
	public event Action? ListingPublished;

	/// <summary>Raised by Cancel; the popup closes.</summary>
	public event Action? Cancelled;

	public override void _Ready()
	{
		AddThemeConstantOverride("separation", 10);

		// The fields scroll; the status and buttons below stay in view at any window size.
		var scroll = new ScrollContainer
		{
			SizeFlagsVertical = SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
		};
		AddChild(scroll);
		var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		column.AddThemeConstantOverride("separation", 12);
		scroll.AddChild(column);

		_heading = new Label { Text = "New listing" };
		_heading.AddThemeFontSizeOverride("font_size", 22);
		column.AddChild(_heading);
		column.AddChild(Hint("Your listing shows on " + BrandConfig.MainEndpoint.TrimEnd('/') + ". Players join the server you choose below."));

		// Listing details.
		var details = new VBoxContainer();
		details.AddThemeConstantOverride("separation", 8);
		_title = new LineEdit { PlaceholderText = "Name of your world", MaxLength = 80, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_description = new TextEdit
		{
			PlaceholderText = "What players do in your world",
			CustomMinimumSize = new Vector2(0, 96),
			WrapMode = TextEdit.LineWrappingMode.Boundary,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
		};
		_genre = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		foreach (string genre in Genres) _genre.AddItem(genre);
		_maxPlayers = new SpinBox { MinValue = 1, MaxValue = 500, Step = 1, Value = 32, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		details.AddChild(Row("Title", _title));
		details.AddChild(Row("Description", _description));
		var genreRow = new HBoxContainer();
		genreRow.AddThemeConstantOverride("separation", 16);
		genreRow.AddChild(Row("Genre", _genre));
		genreRow.AddChild(Row("Max players", _maxPlayers));
		foreach (Node row in genreRow.GetChildren()) ((Control)row).SizeFlagsHorizontal = SizeFlags.ExpandFill;
		details.AddChild(genreRow);
		column.AddChild(Section("Listing", details));

		// Picture.
		var pictureRow = new HBoxContainer();
		pictureRow.AddThemeConstantOverride("separation", 14);
		var frame = new PanelContainer { CustomMinimumSize = new Vector2(224, 126) };
		frame.AddThemeStyleboxOverride("panel", Box(new Color("091426"), BorderColor, 6, 0));
		_picture = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
		};
		frame.AddChild(_picture);
		pictureRow.AddChild(frame);
		var pictureSide = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		var pictureButtons = new HBoxContainer();
		var capture = new Button { Text = "Use world view", TooltipText = "Take a picture of the world as the Creator camera sees it" };
		capture.Pressed += () => CaptureWorldView(userAsked: true);
		var choose = new Button { Text = "Choose image..." };
		choose.Pressed += ChoosePictureFile;
		var remove = new Button { Text = "Remove" };
		remove.Pressed += () =>
		{
			ClearPicture();
			_pictureNote.Text = PlaceId > 0 ? "The current picture stays." : "No picture.";
		};
		pictureButtons.AddChild(capture);
		pictureButtons.AddChild(choose);
		pictureButtons.AddChild(remove);
		pictureSide.AddChild(pictureButtons);
		_includePicture = new CheckBox { Text = "Send this picture", Disabled = true };
		pictureSide.AddChild(_includePicture);
		_pictureNote = Hint("");
		pictureSide.AddChild(_pictureNote);
		pictureSide.AddChild(Hint("A new picture is checked by a moderator; the listing goes live once it is approved."));
		pictureRow.AddChild(pictureSide);
		column.AddChild(Section("Picture", pictureRow));

		// Where players join.
		var join = new VBoxContainer();
		join.AddThemeConstantOverride("separation", 8);
		var choice = new ButtonGroup();
		_ownServer = new CheckBox { Text = "My own server", ButtonGroup = choice, ButtonPressed = true };
		_hosting = new CheckBox { Text = "GoScriptBuild hosting (Creator Pass)", ButtonGroup = choice };
		_ownServer.Toggled += _ => UpdateJoinFields();
		_hosting.Toggled += _ => UpdateJoinFields();
		var choiceRow = new HBoxContainer();
		choiceRow.AddThemeConstantOverride("separation", 18);
		choiceRow.AddChild(_ownServer);
		choiceRow.AddChild(_hosting);
		join.AddChild(choiceRow);

		var own = new VBoxContainer();
		own.AddThemeConstantOverride("separation", 8);
		_autofill = new CheckBox
		{
			Text = "Autofill for my dedicated server",
			TooltipText = "Fills in this computer's public IPv4 address, the default port and the player limit",
		};
		_autofill.Toggled += OnAutofillToggled;
		own.AddChild(_autofill);
		_address = new LineEdit { PlaceholderText = "Public IPv4 address or domain name", MaxLength = 253, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_port = new SpinBox { MinValue = 1, MaxValue = 65535, Step = 1, Value = CreatorService.LanHostPort, CustomMinimumSize = new Vector2(120, 0) };
		var addressRow = new HBoxContainer();
		addressRow.AddThemeConstantOverride("separation", 16);
		Control addressField = Row("Address", _address);
		addressField.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		addressRow.AddChild(addressField);
		addressRow.AddChild(Row("Port", _port));
		own.AddChild(addressRow);
		own.AddChild(Hint("Players connect over UDP. Forward the UDP port on your router to the computer that runs the server."));
		_ownServerFields = own;
		join.AddChild(own);
		_hostingNote = Hint("Your world file is uploaded and runs on GoScriptBuild servers. Needs an active Creator Pass.");
		join.AddChild(_hostingNote);
		column.AddChild(Section("Where players join", join));

		// Status and buttons, always visible.
		_status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, Visible = false };
		AddChild(_status);
		var footer = new HBoxContainer();
		footer.AddThemeConstantOverride("separation", 10);
		var cancel = new Button { Text = "Cancel", CustomMinimumSize = new Vector2(96, 36) };
		cancel.Pressed += () => Cancelled?.Invoke();
		footer.AddChild(cancel);
		_viewLink = new LinkButton { Text = "View on website", Visible = false, SizeFlagsVertical = SizeFlags.ShrinkCenter };
		footer.AddChild(_viewLink);
		footer.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
		_publish = GoScriptBuild.Look.GsbLook.Primary(new Button { Text = "Publish listing", CustomMinimumSize = new Vector2(160, 36) });
		StylePrimary(_publish);
		_publish.Pressed += PublishListing;
		footer.AddChild(_publish);
		AddChild(footer);

		UpdateJoinFields();
	}

	/// <summary>Empties the form and fills it in from the open world.</summary>
	public void StartNew()
	{
		_formGeneration++;
		PlaceId = 0;
		_heading.Text = "New listing";
		_title.Text = ProjectName();
		_description.Text = "";
		SelectGenre("All");
		_maxPlayers.Value = CreatorService.Singleton?.LanHostMaxPlayers ?? 32;
		_ownServer.ButtonPressed = true;
		_autofill.SetPressedNoSignal(false);
		_address.Text = "";
		_port.Value = CreatorService.LanHostPort;
		ClearPicture();
		_viewLink.Visible = false;
		SetStatus("", Muted);
		CaptureWorldView(userAsked: false);
	}

	/// <summary>Fills the form from a saved listing, to update it.</summary>
	public void LoadListing(CreatorPlaceItem item)
	{
		_formGeneration++;
		PlaceId = item.Id;
		_heading.Text = $"Update listing #{item.Id}";
		_title.Text = item.Name ?? "";
		_description.Text = item.Description ?? "";
		SelectGenre(string.IsNullOrEmpty(item.Genre) ? "All" : item.Genre);
		if (item.MaxPlayers > 0) _maxPlayers.Value = item.MaxPlayers;
		bool hosted = string.IsNullOrEmpty(item.Address);
		(hosted ? _hosting : _ownServer).ButtonPressed = true;
		_autofill.SetPressedNoSignal(false);
		_address.Text = item.Address ?? "";
		_port.Value = item.Port > 0 ? item.Port : CreatorService.LanHostPort;
		ClearPicture();
		_pictureNote.Text = "The current picture stays unless you take or choose a new one.";
		if (!string.IsNullOrEmpty(item.IconUrl))
		{
			int generation = _formGeneration;
			WebAssetLoader.Singleton.GetResource(new() { URL = item.IconUrl }, r =>
			{
				if (IsInstanceValid(this) && generation == _formGeneration && _pictureBytes == null)
					_picture.Texture = r as Texture2D;
			});
		}
		ShowViewLink(item.Id);
		SetStatus("", Muted);
	}

	private string ProjectName()
	{
		string name = World?.LinkedSession?.Metadata.ProjectName ?? "";
		return name == "Project Name" ? "" : name.Trim();
	}

	private void SelectGenre(string genre)
	{
		for (int i = 0; i < _genre.ItemCount; i++)
		{
			if (string.Equals(_genre.GetItemText(i), genre, StringComparison.OrdinalIgnoreCase))
			{
				_genre.Select(i);
				return;
			}
		}
		// Keep a genre saved on the website that this list does not have.
		_genre.AddItem(genre);
		_genre.Select(_genre.ItemCount - 1);
	}

	private void UpdateJoinFields()
	{
		bool own = _ownServer.ButtonPressed;
		_ownServerFields.Visible = own;
		_hostingNote.Visible = !own;
	}

	private async void OnAutofillToggled(bool on)
	{
		if (!on) return;
		_ownServer.ButtonPressed = true;
		_port.Value = CreatorService.LanHostPort;
		_maxPlayers.Value = CreatorService.Singleton?.LanHostMaxPlayers ?? _maxPlayers.Value;
		SetStatus("Finding this computer's public address...", Muted);
		_autofill.Disabled = true;
		try
		{
			string? ip = await PublicAddress.LookupIPv4Async(BrandConfig.ApiEndpoint);
			if (!IsInstanceValid(this)) return;
			if (ip == null)
			{
				_autofill.SetPressedNoSignal(false);
				SetStatus("This computer has no public IPv4 address that players can reach. Enter a domain name or IPv4 address for your server.", Danger);
				return;
			}
			_address.Text = ip;
			SetStatus($"Filled in {ip}, port {(int)_port.Value}. Forward UDP port {(int)_port.Value} on your router to this computer so players can join.", Success);
		}
		catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or SocketException)
		{
			if (!IsInstanceValid(this)) return;
			_autofill.SetPressedNoSignal(false);
			SetStatus("Could not reach " + BrandConfig.MainEndpoint.TrimEnd('/') + " over IPv4 to find your address. Enter it yourself.", Danger);
		}
		finally
		{
			if (IsInstanceValid(this)) _autofill.Disabled = false;
		}
	}

	/// <summary>Takes a picture of the world view without the selection gizmos.</summary>
	private async void CaptureWorldView(bool userAsked)
	{
		int generation = _formGeneration;
		WorldContainer? container = World?.Container;
		if (container == null || !IsInstanceValid(container))
		{
			if (userAsked) SetStatus("Open the world tab to take a picture of it.", Danger);
			return;
		}
		bool gizmos = container.UIGizmos.Visible;
		container.UIGizmos.Visible = false;
		try
		{
			await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
			await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
			if (!IsInstanceValid(this) || !IsInstanceValid(container)) return;
			// A picture taken for a form that was reset or switched since is dropped.
			if (!userAsked && generation != _formGeneration) return;
			Image? image = container.Viewport3D.GetTexture()?.GetImage();
			if (SetPicture(image))
			{
				_pictureNote.Text = "Picture of the world view.";
				if (userAsked) SetStatus("", Muted);
			}
			else if (userAsked)
			{
				SetStatus("The world view could not be captured.", Danger);
			}
		}
		finally
		{
			if (IsInstanceValid(container)) container.UIGizmos.Visible = gizmos;
		}
	}

	private void ChoosePictureFile()
	{
		CreatorService.Interface.PromptFileSelect(new()
		{
			Title = "Choose a picture for your listing",
			DialogMode = DisplayServer.FileDialogMode.OpenFile,
			Filters = ["*.png,*.jpg,*.jpeg,*.webp;Images"],
		}, paths =>
		{
			if (!IsInstanceValid(this) || paths.Length == 0 || string.IsNullOrWhiteSpace(paths[0])) return;
			Image? image = Image.LoadFromFile(paths[0]);
			if (!SetPicture(image))
			{
				SetStatus("That file is not a PNG, JPG or WebP image.", Danger);
				return;
			}
			SetStatus("", Muted);
			_pictureNote.Text = "Picture from " + System.IO.Path.GetFileName(paths[0]) + ".";
		});
	}

	/// <summary>
	/// Crops the picture to 16:9 (the website's card shape) and scales it to at most 960x540,
	/// saved as JPEG so it stays well under the site's 1 MB limit.
	/// </summary>
	private bool SetPicture(Image? image)
	{
		if (image == null || image.IsEmpty() || image.GetWidth() < 16 || image.GetHeight() < 9) return false;
		if (image.IsCompressed()) image.Decompress();
		int width = image.GetWidth(), height = image.GetHeight();
		int cropWidth = width, cropHeight = width * 9 / 16;
		if (cropHeight > height)
		{
			cropHeight = height;
			cropWidth = height * 16 / 9;
		}
		Image fitted = image.GetRegion(new Rect2I((width - cropWidth) / 2, (height - cropHeight) / 2, cropWidth, cropHeight));
		fitted.Convert(Image.Format.Rgb8);
		if (cropWidth > 960) fitted.Resize(960, 540, Image.Interpolation.Lanczos);
		_pictureBytes = fitted.SaveJpgToBuffer(0.88f);
		_picture.Texture = ImageTexture.CreateFromImage(fitted);
		_includePicture.Disabled = false;
		_includePicture.ButtonPressed = true;
		return true;
	}

	private void ClearPicture()
	{
		_pictureBytes = null;
		_picture.Texture = null;
		_includePicture.ButtonPressed = false;
		_includePicture.Disabled = true;
		_pictureNote.Text = "";
	}

	private void ShowViewLink(int placeId)
	{
		_viewLink.Uri = BrandConfig.MainEndpoint + "worlds/" + placeId.ToString(CultureInfo.InvariantCulture);
		_viewLink.Visible = true;
	}

	private void SetStatus(string text, Color color)
	{
		_status.Text = text;
		_status.Visible = text.Length > 0;
		_status.AddThemeColorOverride("font_color", color);
	}

	private async void PublishListing()
	{
		if (_publishing) return;
		string token = GoScriptBuildCreatorAPI.Token;
		if (string.IsNullOrWhiteSpace(token))
		{
			SetStatus("Sign in with the Account panel first.", Danger);
			return;
		}
		string title = _title.Text.Trim();
		if (title.Length == 0)
		{
			SetStatus("Give your listing a title.", Danger);
			_title.GrabFocus();
			return;
		}
		bool hosted = _hosting.ButtonPressed;
		string address = hosted ? "" : _address.Text.Trim();
		if (!hosted && address.Length == 0)
		{
			SetStatus("Enter the address players join, or tick Autofill for my dedicated server.", Danger);
			_address.GrabFocus();
			return;
		}
		byte[]? picture = _includePicture.ButtonPressed ? _pictureBytes : null;
		int port = (int)_port.Value;
		int editing = PlaceId;

		_publishing = true;
		_publish.Disabled = true;
		SetStatus(picture != null ? "Publishing the listing and its picture..." : "Publishing the listing...", Muted);
		try
		{
			using var form = new MultipartFormDataContent();
			MultipartForm.AddField(form, "title", title);
			MultipartForm.AddField(form, "description", _description.Text.Trim());
			MultipartForm.AddField(form, "genre", _genre.GetItemText(_genre.Selected));
			MultipartForm.AddField(form, "address", address);
			MultipartForm.AddField(form, "port", port.ToString(CultureInfo.InvariantCulture));
			MultipartForm.AddField(form, "max_players", ((int)_maxPlayers.Value).ToString(CultureInfo.InvariantCulture));
			if (editing > 0) MultipartForm.AddField(form, "placeId", editing.ToString(CultureInfo.InvariantCulture));
			if (picture != null) MultipartForm.AddFile(form, "thumbnail", picture, "thumbnail.jpg", "image/jpeg");

			using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
			client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
			using var response = await client.PostAsync(BrandConfig.ApiEndpoint + "api/places/listing", form);
			using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
			if (!IsInstanceValid(this)) return;
			JsonElement result = doc.RootElement;
			if (!response.IsSuccessStatusCode)
			{
				SetStatus(ErrorText(result, (int)response.StatusCode, hosted, picture != null), Danger);
				return;
			}

			string status = ReadString(result, "status");
			if (status == "pending")
			{
				// Through review, "id" is the review number for a new listing, not a place id.
				SetStatus("Sent for review. A moderator checks the picture; the listing goes live once it is approved.", Success);
				ListingPublished?.Invoke();
				return;
			}
			int placeId = editing > 0 ? editing
				: status == "approved" ? 0
				: result.TryGetProperty("id", out JsonElement idValue) && idValue.TryGetInt32(out int newId) ? newId : 0;
			if (placeId > 0)
			{
				PlaceId = placeId;
				_heading.Text = $"Update listing #{placeId}";
				ShowViewLink(placeId);
			}
			_includePicture.ButtonPressed = false;
			string where = placeId > 0 ? $"Listing #{placeId}" : "Your listing";
			SetStatus(hosted
				? $"{where} is live. Uploading your world for GoScriptBuild hosting..."
				: $"{where} is live. Start your server so players see it online.", Success);
			ListingPublished?.Invoke();
			if (!hosted && placeId > 0) GoScriptBuild.Hosting.HostServerDialog.OfferStart(this, World?.LinkedSession?.ProjectFolderPath ?? "", placeId, port, title, (int)_maxPlayers.Value, _genre.GetItemText(_genre.Selected));

			if (hosted && placeId > 0 && World?.LinkedSession != null)
			{
				bool uploaded = await PublishManager.PublishProject(World.LinkedSession.ProjectFolderPath, placeId);
				if (IsInstanceValid(this))
				{
					SetStatus(uploaded
						? $"Listing #{placeId} is live and your world is uploaded for hosting."
						: $"Listing #{placeId} is live, but the world upload failed. Press Publish listing to try again.", uploaded ? Success : Danger);
				}
			}
		}
		catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or System.IO.IOException)
		{
			if (IsInstanceValid(this)) SetStatus("The listing could not be published: " + ex.Message, Danger);
		}
		finally
		{
			_publishing = false;
			if (IsInstanceValid(this)) _publish.Disabled = false;
		}
	}

	private static string ErrorText(JsonElement result, int statusCode, bool hosted, bool picture)
	{
		string message = ReadString(result, "error");
		string code = ReadString(result, "code");
		if (hosted && message.StartsWith("Self-hosting", StringComparison.Ordinal))
			return "GoScriptBuild hosting needs an active Creator Pass (" + BrandConfig.MainEndpoint + "pass). Or choose My own server.";
		if (code == "totp_required") message += "\nOpen " + BrandConfig.MainEndpoint + "account in a browser, then try again.";
		if (picture && code is "totp_required" or "email_unverified") message += "\nOr untick Send this picture to publish without one now.";
		return message.Length > 0 ? message : $"Publishing failed ({statusCode}).";
	}

	private static string ReadString(JsonElement obj, string name)
		=> obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
			? value.GetString() ?? ""
			: "";

	private static Label Hint(string text)
	{
		var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
		label.AddThemeColorOverride("font_color", Muted);
		label.AddThemeFontSizeOverride("font_size", 13);
		return label;
	}

	/// <summary>A label above its field, so long labels never squeeze the field.</summary>
	private static VBoxContainer Row(string label, Control field)
	{
		var row = new VBoxContainer();
		row.AddThemeConstantOverride("separation", 4);
		var text = new Label { Text = label };
		text.AddThemeColorOverride("font_color", Muted);
		row.AddChild(text);
		row.AddChild(field);
		return row;
	}

	/// <summary>A website-style card with a small blue heading.</summary>
	private static PanelContainer Section(string title, Control content)
	{
		var card = new PanelContainer();
		card.AddThemeStyleboxOverride("panel", Box(CardColor, BorderColor, 8, 14));
		var stack = new VBoxContainer();
		stack.AddThemeConstantOverride("separation", 10);
		var heading = new Label { Text = title.ToUpperInvariant() };
		heading.AddThemeColorOverride("font_color", BlueLight);
		heading.AddThemeFontSizeOverride("font_size", 13);
		stack.AddChild(heading);
		stack.AddChild(content);
		card.AddChild(stack);
		return card;
	}

	private static StyleBoxFlat Box(Color fill, Color? border, int radius, float margin)
	{
		var box = new StyleBoxFlat { BgColor = fill };
		box.SetCornerRadiusAll(radius);
		box.SetContentMarginAll(margin);
		if (border is Color line)
		{
			box.BorderColor = line;
			box.SetBorderWidthAll(1);
		}
		return box;
	}

	/// <summary>The website's orange call-to-action button.</summary>
	private static void StylePrimary(Button button)
	{
		StyleBoxFlat Fill(Color color)
		{
			StyleBoxFlat box = Box(color, null, 6, 8);
			box.ContentMarginLeft = box.ContentMarginRight = 18;
			return box;
		}
		button.AddThemeStyleboxOverride("normal", Fill(Orange));
		button.AddThemeStyleboxOverride("hover", Fill(OrangeHover));
		button.AddThemeStyleboxOverride("pressed", Fill(OrangePressed));
		button.AddThemeStyleboxOverride("disabled", Fill(new Color(Orange, 0.45f)));
		button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		foreach (string key in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" })
			button.AddThemeColorOverride(key, Colors.White);
		button.AddThemeColorOverride("font_disabled_color", new Color(1, 1, 1, 0.6f));
	}
}
