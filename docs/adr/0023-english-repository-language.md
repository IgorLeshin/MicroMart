# ADR-0023: English as the repository language, with a local Russian reading mirror

- Status: Accepted (2026-11-29)
- Date: 2026-11-29
- Related: ADR-0001, [docs/README.md](../README.md#language), [glossary](../glossary.md)

## Context

Until now the project's prose (documents, ADRs, the prompt journal, parts of code comments) was in Russian, and identifiers, code and commits were in English. The owner wants the whole project in English — documents, comments, everything in the repository — while the chat with Claude stays in Russian. The owner reads English poorly, so they need a simple way to read the documentation in Russian.

Constraints: the project is document-driven, so a document is the source of truth and must not have two competing versions; accepted ADRs may only get dated clarifications; code comments cite document sections by their headings.

## Options

1. **Two committed versions of each document** (`x.md` + `x.ru.md`). Easy to read, but every change has to be made twice, the versions drift, and it becomes unclear which one is the truth.
2. **English only, translation on demand in the chat.** Nothing to maintain, but the translation lives only in the chat and is lost.
3. **English source + a generated local Russian mirror.** The English file is the only source of truth; a Russian copy is generated into `docs/.ru/`, is not committed and records the SHA-256 of the source it was translated from, so a stale copy is detected mechanically.

## Decision

Option 3.

- Everything in the repository is in English: documents, ADRs, contracts (`docs/api/`), code comments, log messages, the prompt journal. Verbatim prompts in the journal stay in the language they were written in — they are quotes.
- The chat with the owner is in Russian.
- The Russian mirror lives in `docs/.ru/` (in `.gitignore`): the same tree as `docs/`, and files outside `docs/` (for example `README.md`, `CLAUDE.md`, `web/README.md`) go under `docs/.ru/_repo/`. Each copy starts with `<!-- ru-mirror source=<path> sha256=<hash> -->`. The mirror is never edited by hand.
- The `/ru` skill (`.claude/skills/ru/`) translates a file or all stale files; its script `ru-mirror.js` reports `missing`/`stale`/orphan copies and finalises a translation (header, links rewritten for the mirror's location, anchors mapped by heading position).
- Existing documents are translated in one step (PR-0100). The Russian originals become the first mirror — they are the author's own text. Accepted ADRs get the header line `Translated to English: 2026-11-29 (ADR-0023)`: the content is unchanged, only the language.
- The glossary gets a "Russian" column, the only Russian text kept in English documents, as a reading aid.
- Style: plain technical English — short sentences, no idioms, one term for one concept.

## Consequences

- Reading in Russian costs one `/ru` call per changed document; the translation is done by Claude (tokens, not money in Azure). A stale copy is visible, not silent.
- The mirror is not in git, so a new machine has none until `/ru` is run (see `docs/runbooks/dev-setup.md`); the original Russian texts stay in git history before PR-0100.
- Anchors in links change with the headings: links and code comments that cite sections were updated to the English headings in the same step.
- Any future document change is written in English first; the Russian copy follows, never the other way round.
