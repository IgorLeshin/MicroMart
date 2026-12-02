const test = require("node:test");
const assert = require("node:assert/strict");

const { isGitCommit, stagesInline, evaluateCommit, journalIds } = require("../lib/commit-gate");

test("stagesInline detects git add and commit -a in the same command", () => {
  assert.equal(stagesInline("git add -A && git commit -m x"), true);
  assert.equal(stagesInline("git commit -am x"), true);
  assert.equal(stagesInline("git commit --all -m x"), true);
  assert.equal(stagesInline('git commit -m "feat: add cache"'), false);
});

const trailerCmd = 'git commit -m "feat: x\n\nPrompt: PR-0007"';
const known = new Set(["PR-0007"]);

test("isGitCommit detects commit commands only", () => {
  assert.equal(isGitCommit('git commit -m "x"'), true);
  assert.equal(isGitCommit('git add . && git commit -m "x"'), true);
  assert.equal(isGitCommit("git status"), false);
  assert.equal(isGitCommit("git log --grep commit"), false);
});

test("docs-only commits are allowed without a trailer", () => {
  const r = evaluateCommit({
    command: 'git commit -m "docs: x"',
    files: ["docs/00-vision.md", "README.md", "CLAUDE.md", ".gitignore", ".claude/settings.json"],
    journalIds: new Set(),
  });
  assert.equal(r.allow, true);
});

test("CI, repo-config and license commits are allowed without a trailer", () => {
  const r = evaluateCommit({
    command: 'git commit -m "ci: add workflow"',
    files: [".github/workflows/ci.yml", ".gitattributes", ".editorconfig", "LICENSE", "SECURITY.md"],
    journalIds: new Set(),
  });
  assert.equal(r.allow, true);
});

test("a commit that stages the local prompt journal is blocked", () => {
  const r = evaluateCommit({
    command: 'git commit -m "docs: x"',
    files: ["docs/prompts/phase-01-walking-skeleton.md"],
    journalIds: known,
  });
  assert.equal(r.allow, false);
  assert.match(r.reason, /local only/);
});

test("code commit without trailer is blocked", () => {
  const r = evaluateCommit({ command: 'git commit -m "feat: x"', files: ["src/Catalog/Program.cs"], journalIds: known });
  assert.equal(r.allow, false);
  assert.match(r.reason, /Prompt: PR-/);
});

test("code commit whose trailer is not in the local journal is blocked", () => {
  const r = evaluateCommit({ command: trailerCmd, files: ["src/Catalog/Program.cs"], journalIds: new Set(["PR-0006"]) });
  assert.equal(r.allow, false);
  assert.match(r.reason, /PR-0007/);
  assert.match(r.reason, /docs\/prompts\/phase-/);
});

test("code commit with a trailer found in the local journal is allowed", () => {
  const r = evaluateCommit({ command: trailerCmd, files: ["src/Catalog/Program.cs"], journalIds: known });
  assert.equal(r.allow, true);
});

test("non-commit command is always allowed", () => {
  const r = evaluateCommit({ command: "dotnet build", files: ["src/a.cs"], journalIds: new Set() });
  assert.equal(r.allow, true);
});

test("web and deploy files count as code", () => {
  const r = evaluateCommit({ command: 'git commit -m "feat: x"', files: ["web/src/App.tsx"], journalIds: known });
  assert.equal(r.allow, false);
});

test("every trailer must be in the journal; the reason names only the unknown one", () => {
  const r = evaluateCommit({
    command: 'git commit -m "feat: x\n\nPrompt: PR-0007\nPrompt: PR-0099"',
    files: ["src/a.cs"],
    journalIds: known,
  });
  assert.equal(r.allow, false);
  assert.match(r.reason, /PR-0099/);
  assert.doesNotMatch(r.reason, /PR-0007/);
});

test("a trailer with a longer number is not read as a shorter ID", () => {
  const r = evaluateCommit({ command: 'git commit -m "x\n\nPrompt: PR-00071"', files: ["src/a.cs"], journalIds: known });
  assert.equal(r.allow, false);
});

test("a mix of exempt and code files needs a trailer", () => {
  const r = evaluateCommit({ command: 'git commit -m "feat: x"', files: ["docs/x.md", "src/a.cs"], journalIds: known });
  assert.equal(r.allow, false);
});

test("a commit with no staged files (amend, allow-empty) is allowed", () => {
  const r = evaluateCommit({ command: "git commit --allow-empty -m x", files: [], journalIds: new Set() });
  assert.equal(r.allow, true);
});

test("the journal is blocked even next to code with a valid trailer, including .raw", () => {
  const r = evaluateCommit({
    command: trailerCmd,
    files: ["src/a.cs", "docs/prompts/.raw/2026-12-02.md"],
    journalIds: known,
  });
  assert.equal(r.allow, false);
  assert.match(r.reason, /local only/);
});

test("journalIds reads entry headings only, not mentions", () => {
  const text = "## PR-0090 · 2026-10-03 · FR-WEB-01\n\n- Related: PR-0042\n\n## PR-0091 · 2026-10-04\n";
  assert.deepEqual([...journalIds(text)].sort(), ["PR-0090", "PR-0091"]);
});
