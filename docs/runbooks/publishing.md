# Runbook: making the repository public

Status: Draft · Updated: 2026-12-02

The decision and its reasons: [ADR-0024](../adr/0024-public-repository.md). The repository is prepared but still private; the owner makes it public by hand when ready.

## Done during the preparation (2026-12-02)

| What | Where |
|------|-------|
| MIT license, `SECURITY.md`, a new root `README.md` | repository root |
| The prompt journal removed from git and from the whole history; it stays local in `docs/prompts/` | `.gitignore`, the commit gate in `.claude/hooks/` |
| The personal e-mail replaced by the GitHub `noreply` address in every commit and in the tag `saga-choreography` (`git filter-repo --mailmap`), force-pushed | the git history |
| Old Actions runs deleted (they referenced the old commit SHAs) | GitHub → Actions |
| CodeQL workflow, skipped while the repository is private | `.github/workflows/codeql.yml` |
| Repository settings: description, topics, Projects off, Dependabot alerts and security updates on | GitHub → Settings |
| A release `v0.6.1` for the latest closed phase (6.1), on the current `main` | GitHub → Releases |
| A social preview image | `.github/social-preview.png` |

## When the repository is made public

1. **Settings → General → Danger Zone → Change visibility → Public.**
2. **Settings → General → Social preview:** upload `.github/social-preview.png`.
3. **Settings → Code security:** switch on Secret scanning, Push protection and Private vulnerability reporting (`SECURITY.md` links to it). Check that the CodeQL workflow ran on the next push (Actions → CodeQL); before this it shows as skipped.
4. **Settings → Pages:** Source "Deploy from a branch", branch `main`, folder `/docs`. After the first build the two visualizations open at `https://igorleshin.github.io/MicroMart/architecture/index.html` and `.../architecture/token-boundary.html`. Put the first one into About → Website, and replace the "download a page" note in `README.md` with the Pages links.
5. **Profile:** pin the repository on the GitHub profile.
6. Optional: a ruleset for `main` (block force pushes and deletion). Rulesets are not enforced on private repositories of the free plan, so this step waits for the public switch too.

## Personal settings (once, not per repository)

- GitHub → Settings → Emails: "Keep my email addresses private" and "Block command line pushes that expose my email".
- On every machine, the repository uses the `noreply` address: `git config user.email 187975037+IgorLeshin@users.noreply.github.com`. The global `user.email` may stay personal for other projects.

## Other machines after the history rewrite

Every commit SHA changed. An old clone must not be pulled or pushed: it would bring the old history back, with the personal e-mail. On a second machine: copy its local `docs/prompts/` aside if it has anything new, delete the old clone, clone again (see [dev-setup](dev-setup.md)), put `docs/prompts/` back.
