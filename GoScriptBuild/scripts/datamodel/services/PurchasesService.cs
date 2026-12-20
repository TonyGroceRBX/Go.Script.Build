// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using GoScriptBuild.Client.UI;
using GoScriptBuild.Client.UI.Purchases;
using GoScriptBuild.Client.WebAPI;
using GoScriptBuild.Networking;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Scripting;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;

namespace GoScriptBuild.Datamodel.Services;

[Static("Purchases"), ExplorerExclude, SaveIgnore]
public sealed partial class PurchasesService : Instance
{
	private readonly GSBHttpClient _client = new();
	private readonly Dictionary<string, PurchaseRequest> _pendingPurchases = [];
	private readonly HashSet<Player> _pendingPlayers = [];
	private string _currentPurchaseRef = "";
	private int _currentExpectedPrice = 0;
	private int _currentPurchaseAssetID = 0;
	private UIPurchasePrompt? _purchasePrompt;

	public override void Init()
	{
		if (Root.IsLoaded)
		{
			OnGameReady();
		}
		else
		{
			Root.Loaded.Once(OnGameReady);
		}

		SetProcess(true);
		base.Init();
	}

	private async void OnGameReady()
	{
		if (Root == null || Root.CoreUI == null) return;
		CoreUIRoot root = await Root.CoreUI.WaitRoot();
		_purchasePrompt = root.PurchasePrompt;
		_purchasePrompt?.Requested += OnPurchasePromptRequested;
	}

	public override void PreDelete()
	{
		_purchasePrompt?.Requested -= OnPurchasePromptRequested;
		base.PreDelete();
	}

	private async void OnPurchasePromptRequested(bool accepted)
	{
		if (await TryAnswerPassPromptAsync(accepted)) return; // world passes (proprietary)
		if (!accepted || !Root.Network.IsProd || Root.IsLocalTest)
		{
			SendPurchaseRes(accepted);
			return;
		}
		// The player's own Client pays on the website; the server only checks ownership.
		string? problem = await GoScriptBuild.Client.WebAPI.SiteAccount.BuyForGameAsync(_currentPurchaseAssetID, _currentExpectedPrice);
		if (problem != null) GSB.PrintErr("Purchase failed: ", problem);
		_purchasePrompt?.ShowResult(problem == null, problem);
		SendPurchaseRes(problem == null);
	}

	public override void Process(double delta)
	{
		if (Root != null && Root.Network.IsServer)
		{
			CleanupExpiredPurchases();
		}
		base.Process(delta);
	}

	[ScriptMethod]
	public async Task<bool> PromptAsync(Player player, int assetID)
	{
		ServerGuard();
		if (_pendingPlayers.Contains(player)) return false;

		string refID = Guid.NewGuid().ToString();
		TaskCompletionSource<bool> tcs = new();

		_pendingPurchases[refID] = new()
		{
			Player = player,
			AssetID = assetID,
			TaskSource = tcs,
			Timestamp = DateTime.Now
		};

		_pendingPlayers.Add(player);

		RpcId(player.PeerID, nameof(NetRecvPurchase), assetID, refID);

		return await tcs.Task;
	}

	[ScriptLegacyMethod("Prompt")]
	public void LegacyPrompt(Player player, int assetID, GSBCallback callback)
	{
		ServerGuard();
		PromptAsync(player, assetID).ContinueWith(task =>
		{
			if (task.IsCompletedSuccessfully)
			{
				callback.Invoke(task.Result, "Purchase processed");
			}
			else if (task.IsFaulted && task.Exception != null)
			{
				callback.Invoke(false, "Purchase processing failed");
			}
		});
	}

	[ScriptMethod]
	public async Task<bool> OwnsItemAsync(Player player, int assetID)
	{
		ServerGuard();
		using HttpResponseMessage res = await _client.GetAsync(Globals.ApiUrl($"/v1/store/{assetID}/owner?userID={player.UserID}"));
		res.EnsureSuccessStatusCode();

		APIOwnsItem item = await res.Content.ReadFromJsonAsync(APIGenerationContext.Default.APIOwnsItem);
		return item.Owned;
	}

	private void SendPurchaseRes(bool status)
	{
		RpcId(1, nameof(NetRecvPurchaseRes), _currentPurchaseRef, status, _currentExpectedPrice);
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable)]
	private async void NetRecvPurchase(int assetID, string refID)
	{
		_currentPurchaseRef = refID;

		if (Globals.IsMobileBuild)
		{
			_purchasePrompt?.ShowDisabledNotice();
			SendPurchaseRes(false);
			_currentPurchaseRef = "";
			return;
		}

		GSB.Print("Purchase initiated with ID ", assetID);

		try
		{
			APIStoreItem storeItem = await GoScriptBuildAPI.GetStoreItem(assetID);
			if (!storeItem.Price.HasValue) throw new Exception("This item does not have a price");
			_currentExpectedPrice = storeItem.Price.Value;
			_currentPurchaseAssetID = assetID;
			_purchasePrompt?.Prompt(storeItem);
		}
		catch (Exception ex)
		{
			GSB.PrintErr("Purchase processing failure: ", ex.Message);
		}
	}

	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable)]
	private void NetRecvPurchaseRes(string refID, bool accepted, int expectedPrice)
	{
		int peerID = RemoteSenderId;
		Player? plr = Root.Players.GetPlayerFromPeerID(peerID);

		if (plr != null)
		{
			if (_pendingPurchases.TryGetValue(refID, out var request))
			{
				if (request.Player != plr)
				{
					// Player mismatch
					return;
				}
				_pendingPlayers.Remove(plr);
				if (accepted)
				{
					_pendingPurchases.Remove(refID, out PurchaseRequest req);
					req.ExpectedPrice = expectedPrice;
					RequestProcessPurchase(req);
				}
				else
				{
					// Purchase declined
					_pendingPurchases.Remove(refID);
					request.TaskSource.SetResult(false);
				}
			}
		}
	}

	private async void RequestProcessPurchase(PurchaseRequest req)
	{
		if (!Root.Network.IsProd || Root.IsLocalTest)
		{
			SendProcessSuccessful(req, true);
			return;
		}

		try
		{
			List<KeyValuePair<string, string>> formVariables =
			[
				new("assetID", req.AssetID.ToString()),
				new("userID", req.Player.UserID.ToString()),
				new("expectedPrice", req.ExpectedPrice.ToString()),
				new("timestamp", req.Timestamp.ToString("yyyy-MM-ddTHH:mm:ssZ")),
			];
			FormUrlEncodedContent formContent = new(formVariables);

			GoScriptBuild.Client.WebAPI.GameServerCredentials.Apply(_client);
			using var pa = await _client.PostAsync(
				Globals.ApiUrl("/v1/game/server/purchase"),
				formContent
			);

			pa.EnsureSuccessStatusCode();
			APIPurchaseResponse purchaseRes = await pa.Content.ReadFromJsonAsync(ServerAPIGenerationContext.Default.APIPurchaseResponse);
			SendProcessSuccessful(req, purchaseRes.Success);
		}
		catch (Exception ex)
		{
			GSB.PrintErr("Purchase processing failure: ", ex.Message);
			SendProcessSuccessful(req, false);
		}
	}

	private void SendProcessSuccessful(PurchaseRequest req, bool status)
	{
		req.TaskSource.SetResult(status);
		_pendingPlayers.Remove(req.Player);
		RpcId(req.Player.PeerID, nameof(NetRecvPurchaseProcessRes), _currentPurchaseRef, status);
	}

	[NetRpc(AuthorityMode.Authority, TransferMode = TransferMode.Reliable)]
	private void NetRecvPurchaseProcessRes(string refID, bool success)
	{
		if (refID == _currentPurchaseRef)
		{
			_currentPurchaseRef = "";
		}

		if (success)
		{
			_purchasePrompt?.PlayPurchaseSuccess();
		}
		else
		{
			// TODO: Implement error modal
			_purchasePrompt?.Hide();
		}
	}

	private void CleanupExpiredPurchases()
	{
		if (_pendingPurchases.Count == 0) return;

		List<string> keysToRemove = [];
		DateTime expireTime = DateTime.Now.AddMinutes(-5);

		foreach (var kvp in _pendingPurchases)
		{
			if (kvp.Value.Timestamp < expireTime)
			{
				keysToRemove.Add(kvp.Key);
			}
		}

		foreach (var key in keysToRemove)
		{
			var request = _pendingPurchases[key];
			_pendingPurchases.Remove(key);
			_pendingPlayers.Remove(request.Player);

			request.TaskSource.SetException(new TimeoutException("Purchase request timed out."));
		}
	}

	public struct PurchaseRequest
	{
		public Player Player;
		public int AssetID;
		public int ExpectedPrice;
		public TaskCompletionSource<bool> TaskSource;
		public DateTime Timestamp;
	}

	private void ServerGuard()
	{
		if (!Root.Network.IsServer) throw new InvalidOperationException("Purchases can only be accessed by server");
	}
}
