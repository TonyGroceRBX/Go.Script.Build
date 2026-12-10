# Per-server Google Sheets accounts

This endpoint lets one GoScriptBuild server own its account namespace and player data. Passwords are sent from the client directly to this endpoint over HTTPS; the game sends only a short-lived, one-use token to the game server. The game server verifies the token with its private shared secret. The endpoint stores salted, iterated password hashes and data rows in the selected spreadsheet.

## Setup

1. Create a Google spreadsheet for this server.
2. Open **Extensions → Apps Script**, replace the starter code with `Code.gs`, and save.
3. In Apps Script **Project Settings → Script Properties**, add:
   - `SPREADSHEET_ID`: the ID from the spreadsheet URL.
   - `SERVER_SECRET`: a randomly generated secret. Use the same value in Creator's **Settings → Network → Server Account Secret**. Keep it private.
4. Choose **Deploy → New deployment → Web app**. Set **Execute as** to your account, and access to **Anyone** so players can register/login. Copy the deployed `/exec` URL.
5. In Creator open **Settings → Network**, enter the URL into **Server Account Endpoint** and the same secret into **Server Account Secret**.
6. Click **Host Dedicated Server** or **Host LAN**. The server process receives the secret; it is not passed to clients. Clients will be prompted to register or sign in when they connect.

Do not put the shared secret in a world script, client setting, public repository, server-list entry, or client launch argument. Creator saves settings locally in its user settings file; anyone with access to that PC account can read it. Use a separate deployment and secret per server.

## Player data

The Apps Script also implements `getData` and `setData` for `DatastoreService`. From a server script, use the authenticated player's datastore:

```lua
local store = DatastoreService:GetPlayerDatastore(player, "save")
local coins = store:GetAsync("coins") or 0
store:SetAsync("coins", coins + 1)
```

This stores values in the spreadsheet's `PlayerData` tab, scoped to the server's user ID and datastore name. The provider supports string, number, boolean, and null values, matching the current GoScriptBuild datastore types.

## Operational notes

- Google Apps Script quotas and availability apply; this is suitable for prototypes and small communities, not high-volume production.
- The first account row gets user ID `1`; IDs are assigned from spreadsheet rows and should not be manually reordered or deleted.
- The endpoint allows public register/login requests. Add abuse controls and account recovery before a public launch.
- Current ENet gameplay transport is not encrypted. Passwords travel only over HTTPS, and the short-lived token is one-use, but gameplay packets and tokens are not protected against a network attacker. Do not treat this as production-grade account security until transport encryption is added.

## Server list (Sheets + Apps Script)

A simple, owner-curated server list that shows up for everyone opening the launcher. Only you can edit the sheet; players only see the list.

1. Create a Google Sheet, add a tab named **Servers**.
2. Row 1 headers: `name | address | port | players | maxPlayers | map | genre`. A ready-to-fill template is in `servers.template.csv` (import it via **File → Import**, or copy the rows).
3. Add one row per server (address = your public IP, port = your game port, e.g. `24221`).
4. Open **Extensions → Apps Script**, replace the code with `ServerList.gs`, save.
5. **Project Settings → Script Properties** → add `SPREADSHEET_ID` (the ID from the sheet URL).
6. **Deploy → New deployment → Web app**: **Execute as** = your account, **Who has access** = **Anyone**. Copy the `/exec` URL.
7. In the GoScriptBuild Launcher, click **Add List URL**, paste the `/exec` URL, and refresh the **Internet** tab.

You can add **several** list URLs (e.g. one per community); servers from all of them are merged in the Internet tab. Use **Manage Lists** to remove or clear them. A sample of the JSON the script returns is in `servers.example.json`.

When someone asks to be listed, you add their server row to the sheet yourself. The script only reads the sheet (no public writes), so nobody else can change the list. To take a server down, delete or blank its row.
