// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using GoScriptBuild.Datamodel.Services;
using GoScriptBuild.Shared;
using GoScriptBuild.Client.WebAPI;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System;
using System.Net;
using System.IO;
using System.Net.Sockets;

namespace GoScriptBuild.Tests;

public class DatamodelServiceTest
{
    [Fact]
    public void PackedSleeveKeepsItsOwnEdgesAtEverySupportedMip()
    {
        // High-resolution 1170 x 1118 sheet (2x the 585 x 559 layout).
        var pixels = new byte[1170 * 1118 * 4];
        for (int y = 355 * 2; y < 483 * 2; y++)
            for (int x = 217 * 2; x < 281 * 2; x++) pixels[(y * 1170 + x) * 4 + 3] = 255;
        var panels = new System.Collections.Generic.Dictionary<string, Godot.Rect2I>
        {
            ["RightArm.Front"] = new(217, 355, 64, 128),
            ["RightArm.Right"] = new(151, 355, 64, 128)
        };
        var atlas = GoScriptBuild.Datamodel.GoScriptBuildModel.ClothingAtlas.Pack(pixels, panels);
        // Even a 32x32 mip footprint at a corner contains only the same panel.
        for (int y = 320; y < 640; y++)
            for (int x = 0; x < 192; x++)
            {
                Assert.Equal(255, atlas[(y * 1920 + x) * 4 + 3]);
                Assert.Equal(0, atlas[(y * 1920 + x + 960) * 4 + 3]);
            }
    }

    [Fact]
    public void DesktopStartupWaitsForDestination()
    {
        var args = new System.Collections.Generic.Dictionary<string, string> { ["rendering-driver"] = "opengl3" };
        Assert.True(AppEntry.NeedsDestination(args));
        foreach (string key in new[] { "deeplink", "lan-join", "lan-host", "lan-dedicated", "address", "network", "solo", "ltchild", "subworld" })
        {
            args[key] = "";
            Assert.False(AppEntry.NeedsDestination(args));
            args.Remove(key);
        }
    }

    [Fact]
    public async Task WebsiteJoinRequiresTicketAndDestination()
    {
        string ticket = "gsbj_" + new string('a', 64);
        string link = "goscriptbuild://join/281?address=play.example.org&port=24231";
        var parsed = Globals.ParseDeeplink(link + "&ticket=" + ticket);
        Assert.True(parsed.HasValue);
        Assert.Equal(ticket, parsed.Value.Ticket);
        Assert.Equal(281u, parsed.Value.PlaceId);
        Assert.Equal("play.example.org", parsed.Value.Address);
        Assert.Equal(24231, parsed.Value.Port);
        Assert.Null(Globals.ParseDeeplink(link));
        Assert.Null(Globals.ParseDeeplink(link + "&token=website-session"));
        Assert.Null(Globals.ParseDeeplink(link + "&ticket=website-session"));
        Assert.Null(Globals.ParseDeeplink(link + "&ticket=" + ticket + "&ticket=" + ticket));
        Assert.Null(Globals.ParseDeeplink(link.Replace("24231", "65536") + "&ticket=" + ticket));
        Assert.Null(Globals.ParseDeeplink(link.Replace("play.example.org", "bad%2Fhost") + "&ticket=" + ticket));
        Assert.Equal("edit", Globals.ParseDeeplink("goscriptbuild://edit/281")?.Action);
        Assert.Null(Globals.ParseDeeplink("goscriptbuild://edit/281?ticket=" + ticket)?.Ticket);
        var handler = new TicketHandler(ticket);
        var server = new GSBSiteServerInterface(handler);
        await Assert.ThrowsAsync<InvalidOperationException>(() => server.ValidatePlayer("website-session", 281));
        await Assert.ThrowsAsync<InvalidOperationException>(() => server.ValidatePlayer(ticket, null));
        var identity = await server.ValidatePlayer(parsed.Value.Ticket!, (int)parsed.Value.PlaceId);
        Assert.Equal(1001, identity.UserID);
        Assert.False(identity.CanChat);
        await Assert.ThrowsAsync<HttpRequestException>(() => server.ValidatePlayer(ticket, 281));
        Assert.Equal(2, handler.Requests);
    }

    [Fact]
    public async Task HostedJoinBindsTicketToSelectedLobby()
    {
        var id = Guid.NewGuid();
        string ticket = "gsbj_" + new string('b', 64);
        string link = $"goscriptbuild://join?serverId={id}&placeId=281&eosLobbyId=room";
        Assert.Null(Globals.ParseHostedJoin(link));
        Assert.Null(Globals.ParseHostedJoin(link + "&token=website-session"));
        link += "&ticket=" + ticket;
        Assert.Null(Globals.ParseHostedJoin(link + "&ticket=" + ticket));
        Assert.Null(Globals.ParseHostedJoin(link + "&token=website-session"));
        Assert.Null(Globals.ParseHostedJoin(link.Replace("281&", "0&")));
        Task<string?> Request(string room) => SiteAccount.RequestHostedJoinAsync(id, 281, room, "website-session", new LauncherHandler(id, link));
        await Assert.ThrowsAsync<JsonException>(() => Request("different"));
        var destination = Globals.ParseHostedJoin(await Request("room"));
        Assert.Equal(ticket, destination?.Ticket);
        var server = new GSBSiteServerInterface(new TicketHandler(ticket, id), id.ToString(), "https://example.invalid", "machine-key");
        Assert.Equal(1001, (await server.ValidatePlayer(destination!.Value.Ticket, 281)).UserID);
    }

    private sealed class LauncherHandler(Guid id, string link) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(Globals.ApiUrl($"/api/servers/{id}/join"), request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer website-session", request.Headers.Authorization?.ToString());
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent(JsonSerializer.Serialize(new { uri = link })) });
        }
    }

    private sealed class TicketHandler(string ticket, Guid? server = null) : HttpMessageHandler
    {
        public int Requests;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/v1/game/server/validate", request.RequestUri!.PathAndQuery);
            if (server == null) Assert.Null(request.Headers.Authorization);
            else
            {
                Assert.Equal("Bearer machine-key", request.Headers.Authorization?.ToString());
                Assert.Equal(server.ToString(), Assert.Single(request.Headers.GetValues("X-GSB-Server")));
            }
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            Assert.Equal(ticket, body.RootElement.GetProperty("ticket").GetString());
            Assert.Equal(281, body.RootElement.GetProperty("placeID").GetInt32());
            Assert.False(body.RootElement.TryGetProperty("token", out _));
            if (++Requests > 1) return new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized);
            return new HttpResponseMessage { Content = new StringContent("""{"id":1001,"username":"tester","canChat":false}""") };
        }
    }

	[Fact]
	public void StarterHatsUseTheWebsiteMountOffsets()
	{
		Assert.Equal(new Godot.Vector3(0, -0.22f, 0), GoScriptBuild.Datamodel.Mesh.ResolveHatMountOffset(4096, new Godot.Vector3(0.530f, 0.063f, 0.530f)));
		Assert.Equal(new Godot.Vector3(0, -0.29f, 0.044f), GoScriptBuild.Datamodel.Mesh.ResolveHatMountOffset(248, new Godot.Vector3(0.610f, 0.230f, 0.580f)));
		Assert.Equal(new Godot.Vector3(0, 0, 0.079f), GoScriptBuild.Datamodel.Mesh.ResolveHatMountOffset(656, new Godot.Vector3(0.612f, 0.280f, 0.714f)));
		Assert.Equal(Godot.Vector3.Zero, GoScriptBuild.Datamodel.Mesh.ResolveHatMountOffset(12, new Godot.Vector3(0.5f, 0.5f, 0.5f)));
	}

	[Fact]
	public void Test_HttpURLPass()
	{
		// Inject fake DNS resolver for deterministic tests
		var originalResolver = HttpService.DnsResolver;
		HttpService.DnsResolver = host => host switch
		{
			"127.0.0.1.nip.io" => new[] { IPAddress.Parse("127.0.0.1") },
			"0.0.0.0.nip.io" => new[] { IPAddress.Parse("0.0.0.0") },
			_ => Array.Empty<IPAddress>()
		};
		try
		{
			// -- Local test true -- //
			HttpService.CheckURLPass("https://example.com", true);
			HttpService.CheckURLPass("http://example.com", true);
			HttpService.CheckURLPass("http://localhost:8000", true);

			// Prevent access to non HTTP(S)
			Assert.Throws<InvalidOperationException>(() => HttpService.CheckURLPass("file://hello.txt", true));
			Assert.Throws<InvalidOperationException>(() => HttpService.CheckURLPass("ftp://127.0.0.1:6942", true));

			// -- Local test false -- //

			// Prevent access to non HTTP(S)
			Assert.Throws<InvalidOperationException>(() => HttpService.CheckURLPass("file://hello.txt", false));
			Assert.Throws<InvalidOperationException>(() => HttpService.CheckURLPass("ftp://127.0.0.1:6942", false));

			// Prevent access to private address ranges
			Assert.Throws<InvalidOperationException>(() => HttpService.CheckURLPass("http://localhost:8000", false));
			Assert.Throws<InvalidOperationException>(() => HttpService.CheckURLPass("https://localhost:8000", false));
			Assert.Throws<InvalidOperationException>(() => HttpService.CheckURLPass("https://127.0.0.1:8000", false));
			Assert.Throws<InvalidOperationException>(() => HttpService.CheckURLPass("https://0.0.0.0:8000", false));
			Assert.Throws<InvalidOperationException>(() => HttpService.CheckURLPass("https://127.0.0.1.nip.io:8000", false));
			Assert.Throws<InvalidOperationException>(() => HttpService.CheckURLPass("https://0.0.0.0.nip.io:8000", false));

			// Normal access should pass in production
			HttpService.CheckURLPass("https://example.com", false);
		}
		finally
		{
			HttpService.DnsResolver = originalResolver;
		}
	}

	[Fact]
	public async Task Test_ValidatedConnectRejectsPrivateAddress()
	{
		// DNS rebinding (KI-3): the name passes the up-front check, then the
		// connection lookup returns a private address. The connect callback
		// must refuse instead of connecting.
		Func<string, IPAddress[]> originalResolver = GSBHttpClient.DnsResolver;
		try
		{
			GSBHttpClient.DnsResolver = _ => [IPAddress.Parse("10.0.0.5")];
			GSBHttpClient client = new(validatedConnect: true);
			await Assert.ThrowsAsync<InvalidOperationException>(
				() => client.ConnectValidatedAsync(new DnsEndPoint("rebind.example.com", 8000), CancellationToken.None));

			// One private address among public ones is still a refusal.
			GSBHttpClient.DnsResolver = _ => [IPAddress.Parse("93.184.216.34"), IPAddress.Parse("192.168.1.1")];
			await Assert.ThrowsAsync<InvalidOperationException>(
				() => client.ConnectValidatedAsync(new DnsEndPoint("rebind.example.com", 8000), CancellationToken.None));
		}
		finally
		{
			GSBHttpClient.DnsResolver = originalResolver;
		}
	}

	[Fact]
	public async Task Test_ValidatedConnectPinsValidatedAddress()
	{
		// With private addresses allowed (local tests), the socket must connect
		// to the exact address the resolver returned, not a second lookup.
		Func<string, IPAddress[]> originalResolver = GSBHttpClient.DnsResolver;
		TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		try
		{
			int port = ((IPEndPoint)listener.LocalEndpoint).Port;
			GSBHttpClient.DnsResolver = _ => [IPAddress.Loopback];
			GSBHttpClient client = new(validatedConnect: true, allowPrivateAddress: true);

			using Stream stream = await client.ConnectValidatedAsync(new DnsEndPoint("bind.test", port), CancellationToken.None);
			using TcpClient accepted = await listener.AcceptTcpClientAsync();
			Assert.NotNull(accepted);
		}
		finally
		{
			GSBHttpClient.DnsResolver = originalResolver;
			listener.Stop();
		}
	}
}
