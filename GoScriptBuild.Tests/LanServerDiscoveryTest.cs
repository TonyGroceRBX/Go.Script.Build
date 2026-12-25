// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using GoScriptBuild.Networking;
using System.Linq;
using System.Threading.Tasks;

namespace GoScriptBuild.Tests;

[Collection("LanDiscovery")] // both answer discovery pings on this computer; in parallel one test's ping was answered by the other's server
public class LanServerDiscoveryTest
{
	[Fact]
	public async Task DiscoverAsync_FindsRunningLanServer()
	{
		using LanServerDiscoveryHost host = new("Test World", 24321);

		var servers = await LanServerDiscoveryHost.DiscoverAsync(500);

		Assert.Contains(servers, server => server.Name == "Test World" && server.Port == 24321);
	}

	[Fact]
	public void GetLocalIPv4Addresses_ContainsOnlyIpv4Values()
	{
		string[] addresses = LanServerDiscoveryHost.GetLocalIPv4Addresses();

		Assert.All(addresses, address => Assert.Contains('.', address));
		Assert.DoesNotContain(addresses, address => address.StartsWith("127."));
	}
}