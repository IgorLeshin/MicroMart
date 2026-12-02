#!/usr/bin/env node
// PreToolUse hook (matcher: Bash): blocks `git commit` of code unless its message
// has a 'Prompt: PR-NNNN' trailer that names an entry of the local prompt journal
// (docs/prompts/phase-*.md, not in git), and blocks committing the journal itself.
// Unexpected errors never block (exit 0); a policy violation exits with 2.

const fs = require("fs");
const path = require("path");
const { execFileSync } = require("child_process");
const { isGitCommit, stagesInline, evaluateCommit, journalIds } = require("./lib/commit-gate");

function git(cwd, args) {
  // core.quotepath=off: paths with non-ASCII characters are printed as-is, not quoted.
  return execFileSync("git", ["-c", "core.quotepath=off", ...args], { cwd, encoding: "utf8" })
    .split("\n")
    .filter(Boolean);
}

function changedFiles(cwd, command) {
  if (!stagesInline(command)) return git(cwd, ["diff", "--cached", "--name-only"]);
  // `git status --porcelain` lines look like "XY path"; renames are "old -> new".
  // -uall: without it new directories collapse into one "?? dir/" line.
  return git(cwd, ["status", "--porcelain", "--untracked-files=all"]).map((line) => line.slice(3).split(" -> ").pop());
}

// All entry IDs of the local journal; an empty set if the journal is absent.
function localJournalIds(root) {
  const dir = path.join(root, "docs", "prompts");
  if (!fs.existsSync(dir)) return new Set();
  const ids = new Set();
  for (const name of fs.readdirSync(dir).filter((n) => /^phase-.+\.md$/.test(n))) {
    journalIds(fs.readFileSync(path.join(dir, name), "utf8")).forEach((id) => ids.add(id));
  }
  return ids;
}

let input = "";
process.stdin.setEncoding("utf8");
process.stdin.on("data", (chunk) => (input += chunk));
process.stdin.on("end", () => {
  try {
    const data = JSON.parse(input);
    const command = data.tool_input && typeof data.tool_input.command === "string" ? data.tool_input.command : "";
    if (!isGitCommit(command)) process.exit(0);

    const cwd = data.cwd || process.cwd();
    const root = git(cwd, ["rev-parse", "--show-toplevel"])[0];
    const result = evaluateCommit({ command, files: changedFiles(cwd, command), journalIds: localJournalIds(root) });
    if (result.allow) process.exit(0);

    console.error(result.reason);
    process.exit(2);
  } catch {
    process.exit(0);
  }
});
