const assert = require("node:assert/strict");
const { after, before, test } = require("node:test");
const { createServer } = require("../index");

let service;
let baseUrl;

before(async () => {
	service = createServer();
	await new Promise(resolve => service.app.listen(0, "127.0.0.1", resolve));
	baseUrl = `http://127.0.0.1:${service.app.address().port}`;
});

after(async () => {
	await new Promise((resolve, reject) => service.app.close(error => error ? reject(error) : resolve()));
});

test("health endpoint responds", async () => {
	const response = await fetch(`${baseUrl}/health`);
	assert.equal(response.status, 200);
	assert.deepEqual(await response.json(), { ok: true });
});

test("heartbeat publishes a listing and stale entries expire", async () => {
	const heartbeat = await fetch(`${baseUrl}/v1/servers/heartbeat`, {
		method: "POST",
		headers: { "content-type": "application/json" },
		body: JSON.stringify({ serverId: "test-server-01", name: "My World", port: 24221, players: 2, maxPlayers: 12, map: "Lobby", version: "0.1" })
	});
	assert.equal(heartbeat.status, 200);

	const list = await fetch(`${baseUrl}/v1/servers`);
	const servers = await list.json();
	assert.equal(servers.length, 1);
	assert.equal(servers[0].name, "My World");
	assert.equal(servers[0].port, 24221);
	assert.equal(servers[0].players, 2);
	assert.equal(servers[0].address, "127.0.0.1");

	service.prune(Date.now() + 100_000);
	assert.deepEqual(await (await fetch(`${baseUrl}/v1/servers`)).json(), []);
});

test("invalid heartbeat is rejected", async () => {
	const response = await fetch(`${baseUrl}/v1/servers/heartbeat`, {
		method: "POST",
		headers: { "content-type": "application/json" },
		body: JSON.stringify({ serverId: "x", name: "", port: 70000 })
	});
	assert.equal(response.status, 400);
});