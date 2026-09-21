const test = require("node:test");
const assert = require("node:assert/strict");

const { isGitCommit, stagesInline, evaluateCommit } = require("../lib/commit-gate");

test("stagesInline detects git add and commit -a in the same command", () => {
  assert.equal(stagesInline("git add -A && git commit -m x"), true);
  assert.equal(stagesInline("git commit -am x"), true);
  assert.equal(stagesInline("git commit --all -m x"), true);
  assert.equal(stagesInline('git commit -m "feat: add cache"'), false);
});

const trailerCmd = 'git commit -m "feat: x\n\nPrompt: PR-0007"';

test("isGitCommit detects commit commands only", () => {
  assert.equal(isGitCommit('git commit -m "x"'), true);
  assert.equal(isGitCommit('git add . && git commit -m "x"'), true);
  assert.equal(isGitCommit("git status"), false);
  assert.equal(isGitCommit("git log --grep commit"), false);
});

test("docs-only commits are allowed without journal or trailer", () => {
  const r = evaluateCommit({
    command: 'git commit -m "docs: x"',
    files: ["docs/00-vision.md", "README.md", "CLAUDE.md", ".gitignore", ".claude/settings.json"],
  });
  assert.equal(r.allow, true);
});

test("CI and repo-config only commits are allowed without journal", () => {
  const r = evaluateCommit({
    command: 'git commit -m "ci: add workflow"',
    files: [".github/workflows/ci.yml", ".gitattributes", ".editorconfig"],
  });
  assert.equal(r.allow, true);
});

test("code commit without journal is blocked", () => {
  const r = evaluateCommit({ command: trailerCmd, files: ["src/Catalog/Program.cs"] });
  assert.equal(r.allow, false);
  assert.match(r.reason, /docs\/prompts\/phase-/);
});

test("code commit with journal but without trailer is blocked", () => {
  const r = evaluateCommit({
    command: 'git commit -m "feat: x"',
    files: ["src/Catalog/Program.cs", "docs/prompts/phase-01-walking-skeleton.md"],
  });
  assert.equal(r.allow, false);
  assert.match(r.reason, /Prompt: PR-/);
});

test("code commit with journal and trailer is allowed", () => {
  const r = evaluateCommit({
    command: trailerCmd,
    files: ["src/Catalog/Program.cs", "docs/prompts/phase-01-walking-skeleton.md"],
  });
  assert.equal(r.allow, true);
});

test("non-commit command is always allowed", () => {
  const r = evaluateCommit({ command: "dotnet build", files: ["src/a.cs"] });
  assert.equal(r.allow, true);
});

test("web and deploy files count as code", () => {
  const r = evaluateCommit({ command: trailerCmd, files: ["web/src/App.tsx"] });
  assert.equal(r.allow, false);
});
