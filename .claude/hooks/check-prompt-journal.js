#!/usr/bin/env node
// PreToolUse hook (matcher: Bash): blocks `git commit` of code unless the commit
// includes a prompt-journal update and a 'Prompt: PR-NNNN' trailer.
// Unexpected errors never block (exit 0); a policy violation exits with 2.

const { execFileSync } = require("child_process");
const { isGitCommit, stagesInline, evaluateCommit } = require("./lib/commit-gate");

function git(cwd, args) {
  return execFileSync("git", args, { cwd, encoding: "utf8" })
    .split("\n")
    .filter(Boolean);
}

function changedFiles(cwd, command) {
  if (!stagesInline(command)) return git(cwd, ["diff", "--cached", "--name-only"]);
  // `git status --porcelain` lines look like "XY path"; renames are "old -> new".
  // -uall: without it new directories collapse into one "?? dir/" line.
  return git(cwd, ["status", "--porcelain", "--untracked-files=all"]).map((line) => line.slice(3).split(" -> ").pop());
}

let input = "";
process.stdin.on("data", (chunk) => (input += chunk));
process.stdin.on("end", () => {
  try {
    const data = JSON.parse(input);
    const command = data.tool_input && typeof data.tool_input.command === "string" ? data.tool_input.command : "";
    if (!isGitCommit(command)) process.exit(0);

    const cwd = data.cwd || process.cwd();
    const result = evaluateCommit({ command, files: changedFiles(cwd, command) });
    if (result.allow) process.exit(0);

    console.error(result.reason);
    process.exit(2);
  } catch {
    process.exit(0);
  }
});
