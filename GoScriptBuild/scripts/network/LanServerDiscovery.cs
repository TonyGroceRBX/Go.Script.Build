// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GoScriptBuild.Networking;

public sealed record LanServerInfo(string Name, string Address, int Port, int Players = 0, int MaxPlayers = 0, string Map = "", string Genre = "", int PlaceId = 0);

public sealed class LanServerDiscoveryHost : IDisposable
{
	public const int DiscoveryPort = 24222;
	private const string Probe = "GSB_LAN_DISCOVER_V1";

	private readonly UdpClient _listener;
	private readonly CancellationTokenSource _cancellation = new();
	private static readonly HttpClient DirectoryClient = new() { Timeout = TimeSpan.FromSeconds(90) };
	private static string? _configuredEndpoint;

	public static void ConfigurePublicDirectoryEndpoint(string? endpoint)
	{
		endpoint = endpoint?.Trim().TrimEnd('/');
		_configuredEndpoint = Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? uri) &&
			(uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp)
			? endpoint
			: null;
	}

	public static string? PublicDirectoryEndpoint
	{
		get
		{
			string? endpoint = _configuredEndpoint ?? Environment.GetEnvironmentVariable("GSB_SERVER_DIRECTORY_URL")?.Trim().TrimEnd('/');
			return Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp)
				? endpoint
				: null;
		}
	}

	public static async Task<IReadOnlyList<LanServerInfo>> DiscoverPublicAsync(CancellationToken cancellationToken = default)
	{
		string endpoint = PublicDirectoryEndpoint ?? throw new InvalidOperationException("Set GSB_SERVER_DIRECTORY_URL to use the Internet server list.");
		return await DiscoverFromUrlAsync(endpoint + "/v1/servers", cancellationToken);
	}

	/// <summary>
	/// Fetches a server list from any URL that returns a JSON array of
	/// {name,address,port,players,maxPlayers,map,genre}. Used for the
	/// Google Sheets + Apps Script server list.
	/// </summary>
	public static async Task<IReadOnlyList<LanServerInfo>> DiscoverFromUrlAsync(string url, CancellationToken cancellationToken = default)
	{
		using HttpResponseMessage response = await DirectoryClient.GetAsync(url, cancellationToken);
		response.EnsureSuccessStatusCode();
		using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
		List<LanServerInfo> servers = [];
		foreach (JsonElement element in document.RootElement.EnumerateArray())
		{
			if (!element.TryGetProperty("name", out JsonElement name) ||
				!element.TryGetProperty("address", out JsonElement address) ||
				!element.TryGetProperty("port", out JsonElement port) ||
				!port.TryGetInt32(out int portValue)) continue;
			int players = element.TryGetProperty("players", out JsonElement playerValue) && playerValue.TryGetInt32(out int parsedPlayers) ? parsedPlayers : 0;
			int maxPlayers = element.TryGetProperty("maxPlayers", out JsonElement maxValue) && maxValue.TryGetInt32(out int parsedMax) ? parsedMax : 0;
			string map = element.TryGetProperty("map", out JsonElement mapValue) ? mapValue.GetString() ?? "" : "";
			string genre = element.TryGetProperty("genre", out JsonElement genreValue) ? genreValue.GetString() ?? "" : "";
			servers.Add(new(name.GetString() ?? "Server", address.GetString() ?? "", portValue, players, maxPlayers, map, genre));
		}
		return servers;
	}

	public static async Task PublishHeartbeatAsync(string serverId, string name, int port, int players, int maxPlayers, string map, string version, string genre, CancellationToken cancellationToken)
	{
		string endpoint = PublicDirectoryEndpoint ?? throw new InvalidOperationException("Set GSB_SERVER_DIRECTORY_URL to publish this server.");
		string payload = "{"
			+ $"\"serverId\":{JsonSerializer.Serialize(serverId)},"
			+ $"\"name\":{JsonSerializer.Serialize(name)},"
			+ $"\"port\":{port},\"players\":{players},\"maxPlayers\":{maxPlayers},"
			+ $"\"map\":{JsonSerializer.Serialize(map)},\"version\":{JsonSerializer.Serialize(version)},"
			+ $"\"genre\":{JsonSerializer.Serialize(genre)}"
			+ "}";
		using StringContent content = new(payload, Encoding.UTF8, "application/json");
		using HttpResponseMessage response = await DirectoryClient.PostAsync(endpoint + "/v1/servers/heartbeat", content, cancellationToken);
		response.EnsureSuccessStatusCode();
	}

	public static string[] GetLocalIPv4Addresses()
	{
		List<(string Address, bool HasGateway, bool IsPrivate)> addresses = [];
		foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
		{
			if (networkInterface.OperationalStatus != OperationalStatus.Up || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
			bool hasGateway = networkInterface.GetIPProperties().GatewayAddresses.Any(gateway => gateway.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.Any.Equals(gateway.Address));
			foreach (UnicastIPAddressInformation unicast in networkInterface.GetIPProperties().UnicastAddresses)
			{
				IPAddress address = unicast.Address;
				if (address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(address) || address.GetAddressBytes()[0] == 169) continue;
				byte[] octets = address.GetAddressBytes();
				bool isPrivate = octets[0] == 10 || octets[0] == 192 && octets[1] == 168 || octets[0] == 172 && octets[1] is >= 16 and <= 31;
				addresses.Add((address.ToString(), hasGateway, isPrivate));
			}
		}
		return addresses
			.DistinctBy(item => item.Address)
			.OrderByDescending(item => item.HasGateway)
			.ThenByDescending(item => item.IsPrivate)
			.Select(item => item.Address)
			.ToArray();
	}

	private static IPAddress[] GetBroadcastAddresses()
	{
		HashSet<IPAddress> broadcasts = [IPAddress.Broadcast, IPAddress.Loopback];
		foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
		{
			if (networkInterface.OperationalStatus != OperationalStatus.Up) continue;
			foreach (UnicastIPAddressInformation unicast in networkInterface.GetIPProperties().UnicastAddresses)
			{
				if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || unicast.IPv4Mask == null) continue;
				byte[] address = unicast.Address.GetAddressBytes();
				byte[] mask = unicast.IPv4Mask.GetAddressBytes();
				byte[] broadcast = new byte[4];
				for (int index = 0; index < broadcast.Length; index++)
				{
					broadcast[index] = (byte)(address[index] | ~mask[index]);
				}
				broadcasts.Add(new IPAddress(broadcast));
			}
		}
		return [.. broadcasts];
	}

	/// <summary>GSB: the website listing this server reports to (0 = not listed), sent last in the reply.</summary>
	public int PlaceId { get; set; }

	public LanServerDiscoveryHost(string name, int gamePort, Func<(int Players, int MaxPlayers, string Genre)>? statusProvider = null)
	{
		_listener = GoScriptBuild.Hosting.PortPicker.SharedUdp(DiscoveryPort); // GSB: shared, so many servers can run on one computer
		_ = ListenAsync(name, gamePort, statusProvider, _cancellation.Token);
	}

	private async Task ListenAsync(string name, int gamePort, Func<(int Players, int MaxPlayers, string Genre)>? statusProvider, CancellationToken cancellationToken)
	{
		try
		{
			while (!cancellationToken.IsCancellationRequested)
			{
				UdpReceiveResult request = await _listener.ReceiveAsync(cancellationToken);
				if (Encoding.UTF8.GetString(request.Buffer) == Probe)
				{
					int players = 0, maxPlayers = 0;
					string genre = "";
					if (statusProvider != null)
					{
						(int p, int m, string g) = statusProvider();
						players = p; maxPlayers = m; genre = g ?? "";
					}
					string responseText = $"GSB_LAN_SERVER_V2|{gamePort}|{name}|{players}|{maxPlayers}|{genre}|{PlaceId}";
					byte[] response = Encoding.UTF8.GetBytes(responseText);
					await _listener.SendAsync(response, request.RemoteEndPoint, cancellationToken);
				}
			}
		}
		catch (OperationCanceledException) { }
		catch (ObjectDisposedException) { }
		catch (SocketException) when (cancellationToken.IsCancellationRequested) { }
	}

	public void Dispose()
	{
		_cancellation.Cancel();
		_listener.Dispose();
		_cancellation.Dispose();
	}

	/// <summary>
	/// Pings a single server by address using the LAN discovery protocol (UDP
	/// probe to the discovery port). Returns the server info if it answered, or
	/// null if it is offline / unreachable. This works for ENet (UDP) game
	/// servers, unlike a raw TCP connect.
	/// </summary>
	public static async Task<LanServerInfo?> PingAsync(string address, int timeoutMilliseconds = 1500)
	{
		if (!IPAddress.TryParse(address, out IPAddress? parsed)) return null;
		using UdpClient client = new(AddressFamily.InterNetwork);
		client.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
		byte[] probe = Encoding.UTF8.GetBytes(Probe);
		try
		{
			await client.SendAsync(probe, new IPEndPoint(parsed, DiscoveryPort));
		}
		catch
		{
			return null;
		}
		using CancellationTokenSource timeout = new(timeoutMilliseconds);
		try
		{
			UdpReceiveResult response = await client.ReceiveAsync(timeout.Token);
			string[] parts = Encoding.UTF8.GetString(response.Buffer).Split('|');
			if (parts.Length < 3 || parts[0] != "GSB_LAN_SERVER_V2") return null;
			if (!int.TryParse(parts[1], out int port)) return null;
			int players = parts.Length > 3 && int.TryParse(parts[3], out int pp) ? pp : 0;
			int max = parts.Length > 4 && int.TryParse(parts[4], out int pm) ? pm : 0;
			string genre = parts.Length > 5 ? parts[5] : "";
			return new(parts[2], address, port, players, max, "", genre, GoScriptBuild.Hosting.ListedJoin.PlaceIdFrom(parts));
		}
		catch (OperationCanceledException)
		{
			return null;
		}
	}

	public static async Task<IReadOnlyList<LanServerInfo>> DiscoverAsync(int timeoutMilliseconds = 1200)
	{
		using UdpClient client = new(AddressFamily.InterNetwork) { EnableBroadcast = true };
		client.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
		byte[] probe = Encoding.UTF8.GetBytes(Probe);
		foreach (IPAddress broadcast in GetBroadcastAddresses())
		{
			try { await client.SendAsync(probe, new IPEndPoint(broadcast, DiscoveryPort)); }
			catch (SocketException) { } // a connection without broadcasts, such as a phone's mobile data: the others are still asked
		}

		List<LanServerInfo> servers = [];
		using CancellationTokenSource timeout = new(timeoutMilliseconds);
		try
		{
			while (!timeout.IsCancellationRequested)
			{
				UdpReceiveResult response = await client.ReceiveAsync(timeout.Token);
				string[] parts = Encoding.UTF8.GetString(response.Buffer).Split('|');
				if (parts.Length < 3) continue;
				string address = response.RemoteEndPoint.Address.ToString();
				if (parts[0] == "GSB_LAN_SERVER_V2")
				{
					if (parts.Length < 6 || !int.TryParse(parts[1], out int port2)) continue;
					int players2 = parts.Length > 3 && int.TryParse(parts[3], out int pp) ? pp : 0;
					int max2 = parts.Length > 4 && int.TryParse(parts[4], out int pm) ? pm : 0;
					string genre2 = parts.Length > 5 ? parts[5] : "";
					if (!servers.Any(server => server.Address == address && server.Port == port2))
					{
						servers.Add(new(parts[2], address, port2, players2, max2, "", genre2, GoScriptBuild.Hosting.ListedJoin.PlaceIdFrom(parts)));
					}
				}
				else if (parts[0] == "GSB_LAN_SERVER_V1")
				{
					if (!int.TryParse(parts[1], out int port)) continue;
					if (!servers.Any(server => server.Address == address && server.Port == port))
					{
						servers.Add(new(parts[2], address, port));
					}
				}
			}
		}
		catch (OperationCanceledException) { }
		return servers;
	}
}