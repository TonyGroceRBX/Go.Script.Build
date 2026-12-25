// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Client.WebAPI;
using GoScriptBuild.Shared;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace GoScriptBuild.Providers.Datastore;

public class GSBDatastoreProvider : IDatastoreProvider
{
	private const int MaxReadRequestsPerMinute = 30;
	private const int ReadRequestsPerPlayerModifier = 10;
	private const int MaxWriteRequestsPerMinute = 30;
	private const int WriteRequestsPerPlayerModifier = 10;

	private string _dsKey = "";
	private readonly GSBHttpClient _client = new();
	private static readonly System.Net.Http.HttpClient Hosted = new(new HttpClientHandler {AllowAutoRedirect=false}) {Timeout=TimeSpan.FromSeconds(10)};
	private static int _writing;
	internal static async Task FlushHosted()
	{
		while (System.Threading.Volatile.Read(ref _writing)>0) await Task.Delay(25);
	}
	private static async Task<string> HostedRequest(string path, HttpContent? content = null)
	{
		using var req = new HttpRequestMessage(content == null ? HttpMethod.Get : HttpMethod.Post,
			OS.GetEnvironment("GSB_API_BASE_URL").TrimEnd('/') + "/v1/game/server/datastore/"+path);
		req.Headers.Authorization = new("Bearer",OS.GetEnvironment("GSB_SERVER_SECRET"));
		req.Headers.Add("X-GSB-Server", OS.GetEnvironment("GSB_SERVER_ID"));
		req.Content = content;
		using var response = await Hosted.SendAsync(req);
		response.EnsureSuccessStatusCode();
		return await response.Content.ReadAsStringAsync();
	}
	private readonly Dictionary<string, DatastoreEntry> _data = [];
	private static int _readRequestsThisMinute = 0, _writeRequestThisMinute = 0, _currentMinute = 0;
	private Datamodel.Data.Datastore _ds = null!;

	public void Connect(string key, Datamodel.Data.Datastore ds)
	{
		_dsKey = key;
		_ds = ds;
		GoScriptBuild.Client.WebAPI.GameServerCredentials.Apply(_client);
	}

	public bool UseReadRequest()
	{
		if (_currentMinute != DateTime.Now.Minute)
		{
			_currentMinute = DateTime.Now.Minute;
			_readRequestsThisMinute = 0;
		}

		if (_readRequestsThisMinute >= MaxReadRequestsPerMinute + (ReadRequestsPerPlayerModifier * _ds.DatastoreService.Root.Players.PlayersCount))
		{
			return false;
		}
		else
		{
			_readRequestsThisMinute++;
			return true;
		}
	}

	public bool UseWriteRequest()
	{
		if (_currentMinute != DateTime.Now.Minute)
		{
			_currentMinute = DateTime.Now.Minute;
			_writeRequestThisMinute = 0;
		}

		if (_writeRequestThisMinute >= MaxWriteRequestsPerMinute + (WriteRequestsPerPlayerModifier * _ds.DatastoreService.Root.Players.PlayersCount))
		{
			return false;
		}
		else
		{
			_writeRequestThisMinute++;
			return true;
		}
	}


	public async Task<object?> ReadData(string key)
	{
		if (!UseReadRequest()) throw new GSBDatastoreQuotaException("Read quota exceeded");
		await LoadDatastore();
		if (_data.TryGetValue(key, out DatastoreEntry entry))
		{
			return entry.Value;
		}
		else
		{
			return null;
		}
	}

	public async Task WriteData(string key, object? value)
	{
		if (value != null && !CheckSupportedType(value))
		{
			throw new InvalidOperationException("Invalid value type");
		}
		if (!UseWriteRequest()) throw new GSBDatastoreQuotaException("Write quota exceeded");

		JsonObject json = [];
		JsonNode? valueNode = null;

		if (value == null)
		{
			valueNode = null;
		}
		else if (value is string stringValue)
		{
			valueNode = JsonValue.Create(stringValue);
		}
		else if (value is bool boolValue)
		{
			valueNode = JsonValue.Create(boolValue);
		}
		else if (value is double doubleValue)
		{
			valueNode = JsonValue.Create(doubleValue);
		}

		json.Add(key, valueNode);
		if (value is int or float) json[key] = Convert.ToDouble(value);

		List<KeyValuePair<string, string>> formVariables =
		[
			new("key", _dsKey),
			new("data", json.ToJsonString()),
		];
		FormUrlEncodedContent formContent = new(formVariables);
		System.Threading.Interlocked.Increment(ref _writing);
		try
		{
			if (OS.HasEnvironment("GSB_SERVER_ID"))
			{
				await HostedRequest("set-data",formContent);
				return;
			}
			using var req = await _client.PostAsync(Globals.ApiUrl("/v1/game/server/datastore/set-data"), formContent);
			await BodyOf(req);
		}
		finally { System.Threading.Interlocked.Decrement(ref _writing); }
	}

	private async Task LoadDatastore()
	{
		if (OS.HasEnvironment("GSB_SERVER_ID"))
		{
			string json = await HostedRequest("get-data?key="+Uri.EscapeDataString(_dsKey));
			_data.Clear();
			LoadDatastoreJSON(json);
			return;
		}
		using var req = await _client.GetAsync(Globals.ApiUrl("/v1/game/server/datastore/get-data?key=" + Uri.EscapeDataString(_dsKey)));
		string body = await BodyOf(req);
		_data.Clear();
		LoadDatastoreJSON(body);
	}

	/// <summary>
	/// The website's answer, or an exception when it refused or could not be reached. Do not break: a refusal is also JSON, and
	/// read as data it looks like a player without progress, whose real progress a game would then overwrite.
	/// </summary>
	public static async Task<string> BodyOf(HttpResponseMessage response)
	{
		if (!response.IsSuccessStatusCode) throw new HttpRequestException($"The website did not accept the request ({(int)response.StatusCode}).");
		return await response.Content.ReadAsStringAsync();
	}

	private void LoadDatastoreJSON(string jsonData)
	{
		using JsonDocument document = JsonDocument.Parse(jsonData);
		JsonElement root = document.RootElement;

		foreach (JsonProperty property in root.EnumerateObject())
		{
			DatastoreEntry dsEntry = new() { Timestamp = new DateTimeOffset(DateTime.UtcNow).ToUnixTimeSeconds() };
			JsonElement val = property.Value;

			switch (val.ValueKind)
			{
				case JsonValueKind.True:
				case JsonValueKind.False:
					dsEntry.Value = val.GetBoolean();
					break;
				case JsonValueKind.String:
					dsEntry.Value = val.GetString() ?? "";
					break;
				case JsonValueKind.Number:
					dsEntry.Value = val.GetDouble();
					break;
			}

			_data[property.Name] = dsEntry;
		}
	}

	private static bool CheckSupportedType(object obj)
	{
		if (obj == null) return false;
		if (obj is int) return true;
		if (obj is double) return true;
		if (obj is float) return true;
		if (obj is string) return true;
		if (obj is bool) return true;
		return false;
	}


	public void Dispose()
	{
		_data.Clear();
		GC.SuppressFinalize(this);
	}

	private struct DatastoreEntry
	{
		public object Value;
		public float Timestamp;
	}

	public class GSBDatastoreQuotaException(string msg) : Exception(msg);
}
