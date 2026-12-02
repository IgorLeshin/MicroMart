// Pure logic for the PreToolUse commit gate (see check-prompt-journal.js).
// The prompt journal is local only (not in git): a code commit must carry a
// 'Prompt: PR-NNNN' trailer that names an entry of the local journal.

const JOURNAL_PREFIX = "docs/prompts/";
const TRAILER_PATTERN = /Prompt:\s*(PR-\d{4})\b/g;
const ENTRY_HEADING = /^##\s+(PR-\d{4})\b/gm;
const EXEMPT_PREFIXES = ["docs/", ".claude/", ".github/"];
const EXEMPT_FILES = new Set([
  "README.md",
  "CLAUDE.md",
  "LICENSE",
  "SECURITY.md",
  ".gitignore",
  ".gitattributes",
  ".editorconfig",
]);

function isGitCommit(command) {
  return /\bgit\s+commit\b/.test(command);
}

// True if `git add` / `commit -a` runs inside the same command, so the
// staged list read before execution is stale.
function stagesInline(command) {
  return /\bgit\s+add\b/.test(command) || /\bgit\s+commit\b[^|&;]*\s(-\w*a\w*|--all)\b/.test(command);
}

function isExempt(file) {
  return EXEMPT_FILES.has(file) || EXEMPT_PREFIXES.some((p) => file.startsWith(p));
}

// The entry IDs of a journal file: only the '## PR-NNNN' headings count.
function journalIds(text) {
  return new Set([...text.matchAll(ENTRY_HEADING)].map((m) => m[1]));
}

function block(reason) {
  return { allow: false, reason };
}

function evaluateCommit({ command, files, journalIds: known }) {
  if (!isGitCommit(command)) return { allow: true };

  if (files.some((f) => f.startsWith(JOURNAL_PREFIX))) {
    return block("Blocked: the prompt journal (docs/prompts/) is local only and must not be committed. Unstage it.");
  }
  if (files.every(isExempt)) return { allow: true };

  const trailers = [...command.matchAll(TRAILER_PATTERN)].map((m) => m[1]);
  if (trailers.length === 0) {
    return block("Blocked: the commit changes code; its message needs a trailer 'Prompt: PR-NNNN' (e.g. Prompt: PR-0007).");
  }
  const missing = trailers.filter((id) => !known.has(id));
  if (missing.length > 0) {
    return block(
      `Blocked: ${missing.join(", ")} has no entry in the local prompt journal (docs/prompts/phase-*.md). ` +
        "Add the entry first.",
    );
  }
  return { allow: true };
}

module.exports = { isGitCommit, stagesInline, evaluateCommit, journalIds };
