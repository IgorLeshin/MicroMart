const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("fs");
const os = require("os");
const path = require("path");

const {
  redactSecrets,
  shouldLog,
  readPhase,
  buildEntry,
  MIN_PROMPT_LENGTH,
} = require("../lib/prompt-log");

test("redactSecrets masks telegram-like bot tokens", () => {
  const out = redactSecrets("token 123456789:AAE_abcdefghijklmnopqrstuvwxyz012345 end");
  assert.match(out, /<REDACTED_TELEGRAM_BOT_TOKEN>/);
  assert.doesNotMatch(out, /AAE_abc/);
});

test("redactSecrets masks bearer tokens, github tokens and jwt", () => {
  assert.match(redactSecrets("Authorization: Bearer abc.def-ghi_123"), /<REDACTED_BEARER>/);
  assert.match(redactSecrets("ghp_" + "a".repeat(36)), /<REDACTED_GITHUB_TOKEN>/);
  assert.match(
    redactSecrets("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjMifQ.c2lnbmF0dXJl"),
    /<REDACTED_JWT>/
  );
});

test("redactSecrets masks password values in connection strings", () => {
  const out = redactSecrets("Host=db;Password=SuperSecret1;Port=5432");
  assert.match(out, /Password=<REDACTED_PASSWORD>/);
  assert.doesNotMatch(out, /SuperSecret1/);
  assert.match(out, /Port=5432/);
});

test("redactSecrets leaves ordinary text untouched", () => {
  const text = "Реализуй FR-CAT-01: список товаров с пагинацией";
  assert.equal(redactSecrets(text), text);
});

test("shouldLog rejects short and empty prompts", () => {
  assert.equal(shouldLog(""), false);
  assert.equal(shouldLog("   "), false);
  assert.equal(shouldLog("ok"), false);
  assert.equal(shouldLog("x".repeat(MIN_PROMPT_LENGTH - 1)), false);
});

test("shouldLog accepts substantive prompts and rejects non-strings", () => {
  assert.equal(shouldLog("x".repeat(MIN_PROMPT_LENGTH)), true);
  assert.equal(shouldLog(undefined), false);
  assert.equal(shouldLog(42), false);
});

test("readPhase returns trimmed file content or unknown fallback", () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "phase-"));
  const file = path.join(dir, "CURRENT_PHASE");
  assert.equal(readPhase(file), "unknown");
  fs.writeFileSync(file, "  phase-01\n");
  assert.equal(readPhase(file), "phase-01");
});

test("buildEntry contains time, session, phase, head and redacted prompt", () => {
  const entry = buildEntry({
    time: "10:15:00",
    sessionId: "abc",
    phase: "phase-01",
    head: "1a2b3c4",
    prompt: "Password=Hunter2 implement it please now",
  });
  assert.match(entry, /## 10:15:00/);
  assert.match(entry, /session: abc/);
  assert.match(entry, /phase: phase-01/);
  assert.match(entry, /head: 1a2b3c4/);
  assert.match(entry, /Password=<REDACTED_PASSWORD>/);
  assert.doesNotMatch(entry, /Hunter2/);
});
