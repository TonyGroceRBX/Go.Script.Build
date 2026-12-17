// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Text.Json.Serialization;

namespace GoScriptBuild.Schemas.API;

public struct CreatorAuthResponse
{
	[JsonPropertyName("token")]
	public string Token { get; set; }

	[JsonPropertyName("userID")]
	public int UserID { get; set; }

	[JsonPropertyName("placeID")]
	public int? PlaceID { get; set; }
}

public struct CreatorPlaceItem
{
	[JsonPropertyName("id")]
	public int Id { get; set; }

	[JsonPropertyName("name")]
	public string Name { get; set; }

	[JsonPropertyName("createdAt")]
	public DateTime CreatedAt { get; set; }

	[JsonPropertyName("updatedAt")]
	public DateTime? UpdatedAt { get; set; }

	[JsonPropertyName("iconUrl")]
	public string IconUrl { get; set; }

	// The saved listing, so the publish form opens filled in for an update.
	[JsonPropertyName("description")]
	public string Description { get; set; }

	[JsonPropertyName("genre")]
	public string Genre { get; set; }

	[JsonPropertyName("maxPlayers")]
	public int MaxPlayers { get; set; }

	[JsonPropertyName("address")]
	public string Address { get; set; }

	[JsonPropertyName("port")]
	public int Port { get; set; }
}

public struct CreatorPublishResponse
{
	[JsonPropertyName("restarting")]
	public bool Restarting { get; set; }
	[JsonPropertyName("link")]
	public string Link { get; set; }

	[JsonPropertyName("id")]
	public int Id { get; set; }

	/// <summary>"approved" when the site accepted it at once, else "pending" review.</summary>
	[JsonPropertyName("status")]
	public string Status { get; set; }

	/// <summary>Size of the stored world in bytes. Zero for a model upload.</summary>
	[JsonPropertyName("bytes")]
	public long Bytes { get; set; }

	/// <summary>Website paint-time of the stored world, used to show the current copy.</summary>
	[JsonPropertyName("version")]
	public long Version { get; set; }
}

[JsonSerializable(typeof(CreatorPublishResponse))]
[JsonSerializable(typeof(CreatorPlaceItem))]
[JsonSerializable(typeof(CreatorPlaceItem[]))]
[JsonSerializable(typeof(CreatorAuthResponse))]
[JsonSerializable(typeof(DateTime))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(string))]
internal partial class CreatorAPIGenerationContext : JsonSerializerContext { }
