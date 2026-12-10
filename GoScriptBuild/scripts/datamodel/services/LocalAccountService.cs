// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Shared;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace GoScriptBuild.Datamodel.Services;

/// <summary>
/// File-based, server-side account storage (Minecraft-style). Accounts are
/// stored on the server machine and persist across server restarts.
/// </summary>
public sealed class LocalAccountService
{
	private readonly string _accountsPath;
	private readonly Dictionary<string, AccountRecord> _accounts = [];
	private readonly Dictionary<string, (int UserID, string Username)> _tokens = [];
	private readonly Lock _lock = new();
	private int _nextUserID = 1;

	private sealed class AccountRecord
	{
		public int UserID;
		public string Username = "";
		public string Salt = "";
		public string Hash = "";
		public string Bio = "";
	}

	public LocalAccountService(string dataDir)
	{
		_accountsPath = Path.Join(dataDir, "accounts.txt");
		Load();
		SeedDefaultAccounts();
	}

	// LAUNCHER-ADD: default testing account (admin / admin12).
	private void SeedDefaultAccounts()
	{
		lock (_lock)
		{
			if (_accounts.ContainsKey("admin")) return;
			string salt = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
			AccountRecord r = new()
			{
				UserID = _nextUserID++,
				Username = "admin",
				Salt = salt,
				Hash = HashPassword("admin12", salt),
				Bio = "Default testing account"
			};
			_accounts["admin"] = r;
			Save();
		}
	}

	private void Load()
	{
		try
		{
			if (!File.Exists(_accountsPath)) return;
			foreach (string line in File.ReadAllLines(_accountsPath))
			{
				if (string.IsNullOrWhiteSpace(line)) continue;
				string[] p = line.Split('\t');
				if (p.Length < 4) continue;
				if (!int.TryParse(p[0], out int uid)) continue;
				AccountRecord r = new() { UserID = uid, Username = p[1], Salt = p[2], Hash = p[3] };
				if (p.Length > 4) r.Bio = p[4];
				_accounts[r.Username.ToLowerInvariant()] = r;
				if (uid >= _nextUserID) _nextUserID = uid + 1;
			}
			GSB.Print($"Loaded { _accounts.Count } local account(s)");
		}
		catch (Exception e)
		{
			GSB.PrintErr("Failed to load local accounts: ", e);
		}
	}

	private void Save()
	{
		try
		{
			string? dir = Path.GetDirectoryName(_accountsPath);
			if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
			{
				Directory.CreateDirectory(dir);
			}

			List<string> lines = [];
			foreach (AccountRecord r in _accounts.Values)
			{
				string bio = (r.Bio ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
				lines.Add($"{r.UserID}\t{r.Username}\t{r.Salt}\t{r.Hash}\t{bio}");
			}
			File.WriteAllLines(_accountsPath, lines);
		}
		catch (Exception e)
		{
			GSB.PrintErr("Failed to save local accounts: ", e);
		}
	}

	private static string HashPassword(string password, string salt)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(salt + password)));
	}

	public readonly record struct AuthResult(bool Ok, string Token, string Message, int UserID, string Username);

	public AuthResult Register(string username, string password)
	{
		username = username.Trim();
		if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
		{
			return new(false, "", "Enter a username and password.", 0, "");
		}
		if (username.Length > 24)
		{
			return new(false, "", "Username must be 24 characters or less.", 0, "");
		}

		lock (_lock)
		{
			string key = username.ToLowerInvariant();
			if (_accounts.ContainsKey(key))
			{
				return new(false, "", "That username is already taken.", 0, "");
			}

			string salt = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
			AccountRecord r = new()
			{
				UserID = _nextUserID++,
				Username = username,
				Salt = salt,
				Hash = HashPassword(password, salt)
			};
			_accounts[key] = r;
			Save();

			string token = Guid.NewGuid().ToString("N");
			_tokens[token] = (r.UserID, r.Username);
			return new(true, token, "", r.UserID, r.Username);
		}
	}

	public AuthResult Login(string username, string password)
	{
		username = username.Trim();
		if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
		{
			return new(false, "", "Enter a username and password.", 0, "");
		}

		lock (_lock)
		{
			if (!_accounts.TryGetValue(username.ToLowerInvariant(), out AccountRecord? r))
			{
				return new(false, "", "Unknown username or password.", 0, "");
			}
			if (r.Hash != HashPassword(password, r.Salt))
			{
				return new(false, "", "Unknown username or password.", 0, "");
			}

			string token = Guid.NewGuid().ToString("N");
			_tokens[token] = (r.UserID, r.Username);
			return new(true, token, "", r.UserID, r.Username);
		}
	}

	public bool VerifyToken(string token, out int userID, out string username)
	{
		lock (_lock)
		{
			if (!string.IsNullOrEmpty(token) && _tokens.TryGetValue(token, out (int UserID, string Username) v))
			{
				userID = v.UserID;
				username = v.Username;
				return true;
			}
		}
		userID = 0;
		username = "";
		return false;
	}

	public bool GetBio(int userID, out string bio)
	{
		lock (_lock)
		{
			foreach (AccountRecord r in _accounts.Values)
			{
				if (r.UserID == userID)
				{
					bio = r.Bio ?? "";
					return true;
				}
			}
		}
		bio = "";
		return false;
	}

	public void SetBio(int userID, string bio)
	{
		bio = (bio ?? "").Trim();
		if (bio.Length > 200) bio = bio[..200];
		lock (_lock)
		{
			foreach (AccountRecord r in _accounts.Values)
			{
				if (r.UserID == userID)
				{
					r.Bio = bio;
					Save();
					return;
				}
			}
		}
	}
}