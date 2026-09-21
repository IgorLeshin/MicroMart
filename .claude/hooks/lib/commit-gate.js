// Pure logic for the PreToolUse commit gate (see check-prompt-journal.js).

const JOURNAL_PATTERN = /^docs\/prompts\/phase-[^/]+\.md$/;
const TRAILER_PATTERN = /Prompt:\s*PR-\d{4}/;
const EXEMPT_PREFIXES = ["docs/", ".claude/", ".github/"];
const EXEMPT_FILES = new Set(["README.md", "CLAUDE.md", ".gitignore", ".gitattributes", ".editorconfig"]);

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

function evaluateCommit({ command, files }) {
  if (!isGitCommit(command)) return { allow: true };
  if (files.every(isExempt)) return { allow: true };

  if (!files.some((f) => JOURNAL_PATTERN.test(f))) {
    return {
      allow: false,
      reason:
        "Blocked: the commit changes code but no prompt journal (docs/prompts/phase-*.md) " +
        "is part of it. Add or update the journal entry for this work first.",
    };
  }
  if (!TRAILER_PATTERN.test(command)) {
    return {
      allow: false,
      reason:
        "Blocked: the commit message needs a trailer 'Prompt: PR-NNNN' " +
        "referencing the journal entry (e.g. Prompt: PR-0007).",
    };
  }
  return { allow: true };
}

module.exports = { isGitCommit, stagesInline, evaluateCommit };
