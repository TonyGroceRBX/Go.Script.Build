const http = require("node:http");
const net = require("node:net");

const HEARTBEAT_TTL_MS = 90_000;
const RATE_WINDOW_MS = 60_000;
const MAX_HEARTBEATS_PER_WINDOW = 30;
const MAX_SERVERS = 2_000;

function clientAddress(request) {
	const forwarded = process.env.TRUST_PROXY === "true" ? request.headers["x-forwarded-for"]?.split(",")[0].trim() : null;
	const address = forwarded || request.socket.remoteAddress || "unknown";
	return address.startsWith("::ffff:") ? address.slice(7) : address;
}

function createServer() {
	const servers = new Map();
	const requestCounts = new Map();

	function prune(now = Date.now()) {
		for (const [serverId, entry] of servers)
			if (now - entry.lastSeen > HEARTBEAT_TTL_MS) servers.delete(serverId);
		for (const [address, window] of requestCounts)
			if (now - window.startedAt > RATE_WINDOW_MS) requestCounts.delete(address);
	}

	function send(response, status, body) {
		response.writeHead(status, {
			"access-control-allow-origin": "*",
			"access-control-allow-methods": "GET, POST, OPTIONS",
			"access-control-allow-headers": "content-type",
			"cache-control": "no-store",
			"content-type": "application/json; charset=utf-8"
		});
		response.end(JSON.stringify(body));
	}

	async function readJson(request) {
		let body = "";
		for await (const chunk of request) {
			body += chunk;
			if (body.length > 16_384) throw new RangeError("Request body too large");
		}
		return JSON.parse(body || "{}");
	}

	const app = http.createServer(async (request, response) => {
		if (request.method === "OPTIONS") return send(response, 204, {});
		const url = new URL(request.url, "http://localhost");

		if (request.method === "GET" && url.pathname === "/health")
			return send(response, 200, { ok: true });

		if (request.method === "GET" && url.pathname === "/v1/servers") {
			prune();
			const result = [...servers.values()].map(({ lastSeen, ...server }) => server);
			return send(response, 200, result);
		}

		if (request.method === "POST" && url.pathname === "/v1/servers/heartbeat") {
			const address = clientAddress(request);
			const now = Date.now();
			const rate = requestCounts.get(address) ?? { startedAt: now, count: 0 };
			if (now - rate.startedAt > RATE_WINDOW_MS) {
				rate.startedAt = now;
				rate.count = 0;
			}
			rate.count++;
			requestCounts.set(address, rate);
			if (rate.count > MAX_HEARTBEATS_PER_WINDOW) return send(response, 429, { error: "Too many heartbeats" });

			let data;
			try {
				data = await readJson(request);
			}
			catch (error) {
				return send(response, error instanceof RangeError ? 413 : 400, { error: "Invalid JSON request" });
			}

			if (typeof data.serverId !== "string" || !/^[a-zA-Z0-9_-]{8,80}$/.test(data.serverId))
				return send(response, 400, { error: "Invalid serverId" });
			if (typeof data.name !== "string" || !data.name.trim() || data.name.length > 64)
				return send(response, 400, { error: "Invalid server name" });
			if (!Number.isInteger(data.port) || data.port < 1 || data.port > 65535)
				return send(response, 400, { error: "Invalid game port" });

			prune(now);
			if (!servers.has(data.serverId) && servers.size >= MAX_SERVERS)
				return send(response, 503, { error: "Directory is full" });

			const players = Number.isInteger(data.players) ? Math.max(0, Math.min(data.players, 1024)) : 0;
			const maxPlayers = Number.isInteger(data.maxPlayers) ? Math.max(players, Math.min(data.maxPlayers, 1024)) : 32;
			const gameAddress = net.isIP(address) ? address : "";
			if (!gameAddress) return send(response, 400, { error: "Could not determine server address" });

			servers.set(data.serverId, {
				serverId: data.serverId,
				name: data.name.trim(),
				address: gameAddress,
				port: data.port,
				players,
				maxPlayers,
				map: typeof data.map === "string" ? data.map.slice(0, 96) : "",
				version: typeof data.version === "string" ? data.version.slice(0, 24) : "",
				lastSeen: now
			});
			return send(response, 200, { ok: true, expiresInSeconds: HEARTBEAT_TTL_MS / 1000 });
		}

		return send(response, 404, { error: "Not found" });
	});

	return { app, servers, prune };
}

if (require.main === module) {
	const { app } = createServer();
	const port = Number(process.env.PORT) || 3000;
	app.listen(port, "0.0.0.0", () => console.log(`GoScriptBuild server directory listening on ${port}`));
}

module.exports = { createServer };