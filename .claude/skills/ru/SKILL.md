---
name: ru
description: Translate MicroMart documentation into the local Russian reading mirror docs/.ru/ (ADR-0023). Use when the owner asks to read a document in Russian, runs /ru, or asks which Russian copies are stale. Arguments - file paths, "stale" (default) or "all".
---

# /ru — Russian reading mirror

The repository is in English; the owner reads Russian. The English file is the only source of truth. Its Russian copy in `docs/.ru/` is generated, not committed, and never edited by hand (ADR-0023).

## Arguments

- `/ru <path> [<path>...]` — translate these files (paths relative to the repo root, for example `docs/07-order-saga.md`).
- `/ru` or `/ru stale` — translate every copy that is `missing` or `stale`.
- `/ru all` — re-translate everything (expensive; ask before doing it for more than ~10 files).
- `/ru status` — only report, translate nothing.

## Steps

1. Run `node .claude/skills/ru/ru-mirror.js status` and pick the files to translate. A `headings N vs M` note means the copy's structure no longer matches the source: re-translate it.
2. For each file:
   - Read the English source in full.
   - Write the Russian translation to its mirror path (`docs/X.md` → `docs/.ru/X.md`; a file outside `docs/` → `docs/.ru/_repo/<path>`). Write the body only — no header.
   - Run `node .claude/skills/ru/ru-mirror.js stamp <source>`. It adds the header with the source hash and rewrites links for the mirror's location. `stamp` accepts only a fresh body (links still relative to the English source): if the copy already has a header (an old translation), overwrite the file with the new body first, or write the body elsewhere and pass `--from <file>`. Re-stamping a stamped copy is refused, because its links are already rewritten.
3. Run `status` again and report to the owner, in Russian, which copies were updated and where they are.

## Translation rules

- Keep the Markdown structure exactly: the same headings in the same order and at the same level, the same tables, lists and code blocks. Anchors in the mirror are mapped by heading position, so an extra or missing heading breaks links.
- Translate headings, prose, table cells and Mermaid labels. Do not translate code, identifiers, paths, commands, JSON/YAML, requirement and ADR IDs, status names (`Created`, `Paid`, `Compensated`…), event and command names, or UI labels shown in the app (they are English in the app).
- Keep links as they are in the English source (relative to the source file); `stamp` fixes them.
- Verbatim prompts in the prompt journal are already in the owner's language — copy them unchanged.
- Use the Russian terms from the "Russian" column of `docs/glossary.md`.
- Natural Russian prose, not word-for-word; keep the technical terms the project uses in English (outbox, DLQ, BFF, …) in English.

## Never

- Never edit an English source as part of `/ru`.
- Never commit `docs/.ru/` (it is in `.gitignore`).
