// GoScriptBuild server list — Google Sheets + Apps Script.
//
// Only the sheet owner can edit the "Servers" tab. This script only READS it and
// returns a JSON array that the GoScriptBuild launcher fetches (Internet tab /
// "Set List URL"). Players cannot modify the list; they just see it.
//
// Setup:
//   1. Create a Google Sheet with a tab named "Servers".
//   2. Row 1 headers: name | address | port | players | maxPlayers | map | genre
//   3. Extensions -> Apps Script, paste this file, save.
//   4. Project Settings -> Script Properties -> add SPREADSHEET_ID (from the sheet URL).
//   5. Deploy -> New deployment -> Web app -> Execute as: Me, Who has access: Anyone.
//   6. Copy the /exec URL. In the launcher: "Add List URL" -> paste it.
//      (You can add several lists; servers from all of them are merged.)
//      Manage/remove them under "Manage Lists".
//
// The launcher sends GET; this returns the array. No writes are exposed.

const SERVERS_SHEET = "Servers";
const HEADERS = ["name", "address", "port", "players", "maxPlayers", "map", "genre"];

function doGet() {
  try {
    return json(readServers());
  } catch (error) {
    return json({ error: String(error.message || "Failed to read server list.") });
  }
}

function readServers() {
  const props = PropertiesService.getScriptProperties();
  const id = props.getProperty("SPREADSHEET_ID");
  const ss = id ? SpreadsheetApp.openById(id) : SpreadsheetApp.getActiveSpreadsheet();
  const sheet = ss.getSheetByName(SERVERS_SHEET);
  if (!sheet) return [];

  const values = sheet.getDataRange().getValues();
  if (values.length < 2) return [];

  // Map header names to column indexes (case-insensitive), fall back to fixed order.
  const header = values[0].map(function (h) { return String(h).trim().toLowerCase(); });
  const col = {};
  HEADERS.forEach(function (key) {
    col[key] = header.indexOf(key.toLowerCase());
  });

  const out = [];
  for (let r = 1; r < values.length; r++) {
    const row = values[r];
    const name = cell(row, col.name);
    const address = cell(row, col.address);
    const port = parseInt(cell(row, col.port), 10);
    if (!name || !address || !port) continue;
    out.push({
      name: name,
      address: address,
      port: port,
      players: intOr(cell(row, col.players), 0),
      maxPlayers: intOr(cell(row, col.maxPlayers), 0),
      map: cell(row, col.map),
      genre: cell(row, col.genre)
    });
  }
  return out;
}

function cell(row, index) {
  if (index == null || index < 0 || index >= row.length) return "";
  return String(row[index] == null ? "" : row[index]).trim();
}

function intOr(value, fallback) {
  const n = parseInt(value, 10);
  return isNaN(n) ? fallback : n;
}

function json(data) {
  return ContentService.createTextOutput(JSON.stringify(data))
    .setMimeType(ContentService.MimeType.JSON);
}