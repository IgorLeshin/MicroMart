// Pure helpers for the UserPromptSubmit hook (see log-prompt.js).
const fs = require("fs");

const MIN_PROMPT_LENGTH = 25;

// Best-effort redaction. The raw log is git-ignored, but redact anyway:
// regexes miss things a human would catch.
const SECRET_PATTERNS = [
  { regex: /\b\d{6,10}:[A-Za-z0-9_-]{30,40}\b/g, label: "TELEGRAM_BOT_TOKEN" },
  { regex: /\bgh[pousr]_[A-Za-z0-9]{30,}\b/g, label: "GITHUB_TOKEN" },
  { regex: /\beyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\b/g, label: "JWT" },
  { regex: /\bBearer\s+[A-Za-z0-9._~+/=-]+/gi, label: "BEARER" },
  { regex: /\b[A-Za-z0-9_\-/+]{40,}\b/g, label: "POSSIBLE_SECRET" },
];

const PASSWORD_PATTERN = /\b(Password|Pwd|AccountKey|SharedAccessKey)=([^;\s]+)/gi;

function redactSecrets(text) {
  const withoutPasswords = text.replace(
    PASSWORD_PATTERN,
    (_match, key) => `${key}=<REDACTED_PASSWORD>`
  );
  return SECRET_PATTERNS.reduce(
    (acc, { regex, label }) => acc.replace(regex, `<REDACTED_${label}>`),
    withoutPasswords
  );
}

function shouldLog(prompt) {
  return typeof prompt === "string" && prompt.trim().length >= MIN_PROMPT_LENGTH;
}

function readPhase(file) {
  try {
    const value = fs.readFileSync(file, "utf8").trim();
    return value || "unknown";
  } catch {
    return "unknown";
  }
}

function buildEntry({ time, sessionId, phase, head, prompt }) {
  const meta = `session: ${sessionId} | phase: ${phase} | head: ${head}`;
  return `\n## ${time}\n\n${meta}\n\n${redactSecrets(prompt)}\n`;
}

module.exports = { MIN_PROMPT_LENGTH, redactSecrets, shouldLog, readPhase, buildEntry };
