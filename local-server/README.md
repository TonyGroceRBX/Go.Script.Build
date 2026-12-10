# GoScriptBuild Server Directory

Small, dependency-free HTTP master server for the optional Internet tab in the Creator server browser. LAN discovery continues to work without this service.

## Run locally

```sh
npm start
npm test
```

The service listens on `PORT` (default `3000`). Configure the Creator and dedicated server processes with `GSB_SERVER_DIRECTORY_URL=http://127.0.0.1:3000` for local testing.

## Deploy for free

Render offers free web services for hobby projects. Create a Render Blueprint from this repository using the root `render.yaml`, or create a Node web service with root directory `local-server`, build command `npm install`, and start command `npm start`. Set `TRUST_PROXY=true` so the directory uses the address forwarded by Render's proxy.

Set `GSB_SERVER_DIRECTORY_URL` on both the game host and player clients to the deployed HTTPS URL. The Creator's server browser has **LAN** and **Internet** tabs; the Internet tab uses this endpoint. On Linux, launch from a terminal with:

```sh
GSB_SERVER_DIRECTORY_URL=https://YOUR-SERVICE.onrender.com builds/GoScriptBuildCreator
```

The server refreshes its listing every 30 seconds; entries expire after 90 seconds without a heartbeat. The Render free service sleeps after 15 minutes without inbound traffic, loses in-memory listings when it restarts, and has a monthly free-instance-hours cap. A running game host keeps it awake; when no game is hosted, the next browser request may wait for a cold start. This is suitable for testing, not a guaranteed always-on production directory.

Game traffic still goes directly over UDP to each listed host. Forward UDP `24221` on the host's router and firewall for Internet players. The directory does not relay or proxy game traffic.

## API

- `GET /health`
- `GET /v1/servers`
- `POST /v1/servers/heartbeat`

Listings are in-memory and public. Basic validation and per-IP heartbeat rate limits are included, but this prototype is not a hardened public service; add stronger abuse protection before operating a large public directory.