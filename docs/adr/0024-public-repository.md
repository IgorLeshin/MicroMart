# ADR-0024: Preparing the repository to be public — license, local prompt journal, security scanning

- Status: Accepted (2026-12-02)
- Date: 2026-12-02
- Related: ADR-0009 (GitHub Actions), ADR-0023 (repository language), [runbooks/dev-setup.md](../runbooks/dev-setup.md), [runbooks/publishing.md](../runbooks/publishing.md)

## Context

The owner wants to show the repository as a portfolio project, so it will become public on GitHub. The owner makes it public later, by hand; this decision covers only the preparation.

Until now the repository was private, and four things were acceptable that are not acceptable in a public one:

- There was no license. Without one, the code is "all rights reserved": readers can look at it but not reuse it.
- The prompt journal (`docs/prompts/`) was in git. It quotes the owner's chat prompts verbatim. The owner does not want them public.
- 46 commits and one tag carried the owner's personal e-mail address as author or tagger.
- GitHub security features that are free only for public repositories (code scanning, secret scanning) were not used.

## Options

For the prompt journal:

1. **Keep it in git.** It shows the process, but the owner does not want the prompts public.
2. **Move it to a separate private repository.** It keeps history and sync between machines, but it adds a second repository and a nested-repository setup.
3. **Keep it local only, in `.gitignore`, and remove it from the git history.** Simple. The journal does not move between machines through git.

For the personal e-mail: keep the history (the address becomes public), or rewrite the history once with `git filter-repo` before the repository is public (the SHAs change; only one person has clones, so this is safe now and not later).

## Decision

- **License:** MIT (`LICENSE` in the root). It is the usual choice for a portfolio project.
- **Prompt journal:** option 3. `docs/prompts/` is in `.gitignore` and is removed from the whole git history. The journal process does not change otherwise: Claude still writes an entry per implementation prompt (`CLAUDE.md`). The commit gate now checks that the `Prompt: PR-NNNN` trailer names an entry that exists in the **local** journal, and it blocks a commit that stages `docs/prompts/`. Old commit messages keep their `Prompt:` trailers: they are only IDs.
- **E-mail:** the history is rewritten once with `git filter-repo --mailmap` (author, committer and tagger), together with the journal removal, and force-pushed. New commits use the GitHub `noreply` address (repository `user.email`).
- **Security scanning:** a CodeQL workflow (`.github/workflows/codeql.yml`) for C#, JavaScript/TypeScript and GitHub Actions; it is skipped while the repository is private, because code scanning of private repositories needs a paid plan. Dependabot alerts and security updates are on. Secret scanning and push protection are switched on after the repository is public.
- **Credentials in the repository:** the passwords and client secrets in `deploy/` are local development values, all named `*-dev-only`. `SECURITY.md` says so.
- **Presentation:** a new root `README.md` for an outside reader; GitHub topics; a release for the latest closed phase (`v0.6.1`); GitHub Pages for the two architecture visualizations after the repository is public. The steps are in [runbooks/publishing.md](../runbooks/publishing.md).

## Consequences

- The journal does not move between machines through git. To continue on another machine, copy `docs/prompts/` by hand (see dev-setup). Two machines must still not work at the same time, or the `PR-NNNN` counter diverges.
- The history rewrite changes every commit SHA and the tag `saga-choreography`. Every existing clone (including a second machine) must be cloned again; `git pull` on an old clone would merge two histories. Old SHAs in documents or Actions run pages no longer resolve.
- `PR-NNNN` IDs in commit messages point to a journal that a reader of the public repository cannot see.
- The CodeQL job shows as skipped until the repository is public.
