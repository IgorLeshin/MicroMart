#!/usr/bin/env node
// UserPromptSubmit hook: appends the user's prompt (redacted) to the git-ignored
// raw log docs/prompts/.raw/<date>.md, tagged with phase and git HEAD.
// Must never block the prompt: all failures are swallowed.

const fs = require("fs");
const path = require("path");
const { execFileSync } = require("child_process");
const { shouldLog, readPhase, buildEntry } = require("./lib/prompt-log");

function gitHead(cwd) {
  try {
    return execFileSync("git", ["rev-parse", "--short", "HEAD"], {
      cwd,
      encoding: "utf8",
      stdio: ["ignore", "pipe", "ignore"],
    }).trim();
  } catch {
    return "none";
  }
}

let input = "";
process.stdin.on("data", (chunk) => (input += chunk));
process.stdin.on("end", () => {
  try {
    const data = JSON.parse(input);
    if (!shouldLog(data.prompt)) process.exit(0);

    const cwd = data.cwd || process.cwd();
    const now = new Date();
    const dir = path.join(cwd, "docs", "prompts", ".raw");
    fs.mkdirSync(dir, { recursive: true });

    const entry = buildEntry({
      time: now.toTimeString().slice(0, 8),
      sessionId: data.session_id || "unknown",
      phase: readPhase(path.join(cwd, "docs", "prompts", "CURRENT_PHASE")),
      head: gitHead(cwd),
      prompt: data.prompt,
    });
    fs.appendFileSync(path.join(dir, `${now.toISOString().slice(0, 10)}.md`), entry, "utf8");
  } catch {
    // Never fail the prompt because logging failed.
  }
  process.exit(0);
});
