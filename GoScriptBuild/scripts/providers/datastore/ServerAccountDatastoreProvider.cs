// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using GoScriptBuild.Datamodel.Data;
using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace GoScriptBuild.Providers.Datastore;

public sealed class ServerAccountDatastoreProvider : IDatastoreProvider
{
	private static readonly System.Net.Http.HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(15) };
	private string _endpoint = string.Empty;
	private string _secret = string.Empty;
	private string _scope = string.Empty;

	public void Connect(string key, GoScriptBuild.Datamodel.Data.Datastore datastore)
	{
		_scope = key;
		GoScriptBuild.Datamodel.Services.NetworkService network = datastore.DatastoreService.Root.Network;
		_endpoint = network.ServerAccountEndpoint;
		_secret = network.ServerAccountSecret;
	}

	public async Task<object?> ReadData(string key)
	{
		using JsonDocument response = await SendAsync(new { action = "getData", serverSecret = _secret, scope = _scope, key });
		JsonElement root = response.RootElement;
		if (!root.TryGetProperty("ok", out JsonElement ok) || !ok.GetBoolean())
			throw new InvalidOperationException("The configured account service rejected the datastore read.");
		if (!root.TryGetProperty("found", out JsonElement found) || !found.GetBoolean() || !root.TryGetProperty("value", out JsonElement value))
			return null;
		return value.ValueKind switch
		{
			JsonValueKind.String => value.GetString(),
			JsonValueKind.True => true,
			JsonValueKind.False => false,
			JsonValueKind.Number => value.GetDouble(),
			_ => null
		};
	}

	public async Task WriteData(string key, object? value)
	{
		using JsonDocument response = await SendAsync(new { action = "setData", serverSecret = _secret, scope = _scope, key, value });
		if (!response.RootElement.TryGetProperty("ok", out JsonElement ok) || !ok.GetBoolean())
			throw new InvalidOperationException("The configured account service rejected the datastore write.");
	}

	private async Task<JsonDocument> SendAsync<T>(T payload)
	{
		if (!Uri.TryCreate(_endpoint, UriKind.Absolute, out Uri? endpoint) || endpoint.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(_secret))
			throw new InvalidOperationException("Configure an HTTPS server account endpoint and server secret before using its datastore.");
		using StringContent content = new(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
		using HttpResponseMessage response = await Client.PostAsync(endpoint, content);
		response.EnsureSuccessStatusCode();
		return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
	}

	public void Dispose() { }
}