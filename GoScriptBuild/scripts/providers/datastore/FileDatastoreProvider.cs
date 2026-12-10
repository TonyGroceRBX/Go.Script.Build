// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel.Data;
using GoScriptBuild.Shared;
using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace GoScriptBuild.Providers.Datastore;

/// <summary>
/// File-based datastore that persists per-key data on the server machine so
/// it survives server restarts. Each key is stored as a JSON file.
/// </summary>
public sealed class FileDatastoreProvider : IDatastoreProvider
{
	private readonly string _dir;

	public FileDatastoreProvider(string dataDir)
	{
		_dir = Path.Join(dataDir, "datastore");
	}

	private string PathForKey(string key)
	{
		string safe = key.Replace('/', '_').Replace('\\', '_');
		return Path.Join(_dir, safe + ".json");
	}

	public void Connect(string key, GoScriptBuild.Datamodel.Data.Datastore ds)
	{
	}

	public Task WriteData(string key, object? value)
	{
		try
		{
			if (!Directory.Exists(_dir))
			{
				Directory.CreateDirectory(_dir);
			}

			string json = value is null
				? "null"
				: JsonSerializer.Serialize(value, value.GetType());
			File.WriteAllText(PathForKey(key), json);
		}
		catch (Exception e)
		{
			GSB.PrintErr($"Datastore write failed for '{key}': ", e);
		}
		return Task.CompletedTask;
	}

	public Task<object?> ReadData(string key)
	{
		try
		{
			string path = PathForKey(key);
			if (!File.Exists(path))
			{
				return Task.FromResult<object?>(null);
			}

			string json = File.ReadAllText(path);
			JsonElement el = JsonSerializer.Deserialize<JsonElement>(json);
			object? result = el.ValueKind switch
			{
				JsonValueKind.Number => el.TryGetInt64(out long l) ? l : el.GetDouble(),
				JsonValueKind.String => el.GetString(),
				JsonValueKind.True => true,
				JsonValueKind.False => false,
				JsonValueKind.Null => null,
				_ => el
			};
			return Task.FromResult(result);
		}
		catch (Exception e)
		{
			GSB.PrintErr($"Datastore read failed for '{key}': ", e);
			return Task.FromResult<object?>(null);
		}
	}

	public void Dispose()
	{
	}
}