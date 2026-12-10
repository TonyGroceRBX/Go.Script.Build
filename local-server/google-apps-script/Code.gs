const USERS_SHEET = "Users";
const DATA_SHEET = "PlayerData";
const TOKEN_TTL_SECONDS = 900;
const PASSWORD_HASH_ROUNDS = 12000;

function doPost(event) {
  try {
    const request = JSON.parse(event.postData.contents || "{}");
    switch (request.action) {
      case "register": return json(registerAccount(request));
      case "login": return json(loginAccount(request));
      case "verify": return json(verifyToken(request));
      case "getData": return json(readPlayerData(request));
      case "setData": return json(writePlayerData(request));
      default: return json({ ok: false, message: "Unknown action." });
    }
  } catch (error) {
    return json({ ok: false, message: String(error.message || "Request failed.") });
  }
}

function registerAccount(request) {
  const username = normalizeUsername(request.username);
  const password = String(request.password || "");
  if (password.length < 10 || password.length > 256) throw new Error("Password must be 10 to 256 characters.");

  const lock = LockService.getScriptLock();
  lock.waitLock(10000);
  try {
    const sheet = getSheet(USERS_SHEET, ["userId", "username", "normalized", "salt", "passwordHash"]);
    const rows = sheet.getDataRange().getValues();
    if (rows.slice(1).some(row => String(row[2]) === username.toLowerCase())) throw new Error("That username is already registered on this server.");
    const userId = Math.max(1, sheet.getLastRow());
    const salt = Utilities.getUuid() + Utilities.getUuid();
    const passwordHash = hashPassword(salt, password);
    sheet.appendRow([userId, username, username.toLowerCase(), salt, passwordHash]);
    return issueToken(userId, username);
  } finally {
    lock.releaseLock();
  }
}

function loginAccount(request) {
  const username = normalizeUsername(request.username);
  const password = String(request.password || "");
  const sheet = getSheet(USERS_SHEET, ["userId", "username", "normalized", "salt", "passwordHash"]);
  const rows = sheet.getDataRange().getValues();
  const row = rows.slice(1).find(item => String(item[2]) === username.toLowerCase());
  if (!row || hashPassword(String(row[3]), password) !== String(row[4])) throw new Error("Username or password is incorrect.");
  return issueToken(Number(row[0]), String(row[1]));
}

function verifyToken(request) {
  requireServerSecret(request.serverSecret);
  const token = String(request.token || "");
  const cache = CacheService.getScriptCache();
  const userId = cache.get("token:" + token);
  if (!userId) return { ok: false, message: "Login token expired." };
  cache.remove("token:" + token);
  const sheet = getSheet(USERS_SHEET, ["userId", "username", "normalized", "salt", "passwordHash"]);
  const row = sheet.getDataRange().getValues().slice(1).find(item => String(item[0]) === userId);
  if (!row) return { ok: false, message: "Account no longer exists." };
  return { ok: true, userId: Number(row[0]), username: String(row[1]) };
}

function readPlayerData(request) {
  requireServerSecret(request.serverSecret);
  const scope = validateDataKey(request.scope, "scope");
  const key = validateDataKey(request.key, "key");
  const sheet = getSheet(DATA_SHEET, ["scope", "key", "valueJson", "updatedAt"]);
  const row = sheet.getDataRange().getValues().slice(1).find(item => String(item[0]) === scope && String(item[1]) === key);
  if (!row) return { ok: true, found: false };
  return { ok: true, found: true, value: JSON.parse(String(row[2])) };
}

function writePlayerData(request) {
  requireServerSecret(request.serverSecret);
  const scope = validateDataKey(request.scope, "scope");
  const key = validateDataKey(request.key, "key");
  const sheet = getSheet(DATA_SHEET, ["scope", "key", "valueJson", "updatedAt"]);
  const rows = sheet.getDataRange().getValues();
  const rowIndex = rows.findIndex((row, index) => index > 0 && String(row[0]) === scope && String(row[1]) === key);
  if (request.value === null || request.value === undefined) {
    if (rowIndex > 0) sheet.deleteRow(rowIndex + 1);
    return { ok: true };
  }
  const valueJson = JSON.stringify(request.value);
  if (valueJson.length > 45000) throw new Error("Value is too large for a spreadsheet cell.");
  const record = [scope, key, valueJson, new Date().toISOString()];
  if (rowIndex > 0) sheet.getRange(rowIndex + 1, 1, 1, record.length).setValues([record]);
  else sheet.appendRow(record);
  return { ok: true };
}

function issueToken(userId, username) {
  const token = Utilities.getUuid() + Utilities.getUuid();
  CacheService.getScriptCache().put("token:" + token, String(userId), TOKEN_TTL_SECONDS);
  return { ok: true, token: token, userId: userId, username: username };
}

function hashPassword(salt, password) {
  let digest = Utilities.newBlob(salt + password).getBytes();
  for (let round = 0; round < PASSWORD_HASH_ROUNDS; round++) {
    digest = Utilities.computeDigest(Utilities.DigestAlgorithm.SHA_256, digest);
  }
  return Utilities.base64Encode(digest);
}

function normalizeUsername(value) {
  const username = String(value || "").trim();
  if (!/^[A-Za-z0-9_]{3,24}$/.test(username)) throw new Error("Username must be 3 to 24 letters, numbers, or underscores.");
  return username;
}

function validateDataKey(value, label) {
  const key = String(value || "");
  if (!key || key.length > 64) throw new Error("Invalid " + label + ".");
  return key;
}

function requireServerSecret(value) {
  const expected = PropertiesService.getScriptProperties().getProperty("SERVER_SECRET");
  if (!expected || String(value || "") !== expected) throw new Error("Server authorization failed.");
}

function getSheet(name, headers) {
  const spreadsheetId = PropertiesService.getScriptProperties().getProperty("SPREADSHEET_ID");
  if (!spreadsheetId) throw new Error("Set SPREADSHEET_ID in script properties.");
  const spreadsheet = SpreadsheetApp.openById(spreadsheetId);
  let sheet = spreadsheet.getSheetByName(name);
  if (!sheet) sheet = spreadsheet.insertSheet(name);
  if (sheet.getLastRow() === 0) sheet.appendRow(headers);
  return sheet;
}

function json(value) {
  return ContentService.createTextOutput(JSON.stringify(value)).setMimeType(ContentService.MimeType.JSON);
}
