#!/usr/bin/env node
// CLI for the Russian reading mirror (see SKILL.md, ADR-0023).
//
//   node .claude/skills/ru/ru-mirror.js status [--json]
//       Every English Markdown source and its mirror: ok | stale | missing,
//       plus orphans (a mirror whose source is gone) and heading-count mismatches.
//   node .claude/skills/ru/ru-mirror.js stamp <source> [--from <file>]
//       Finalises a fresh translation: takes the body from --from (or from the
//       mirror file itself), rewrites links for the mirror's location and
//       prepends the header with the source's current SHA-256.

const fs = require("fs");
const path = require("path");
const { execFileSync } = require("child_process");
const m = require("./lib/mirror");

const root = execFileSync("git", ["rev-parse", "--show-toplevel"], { encoding: "utf8" }).trim();
const abs = (rel) => path.join(root, rel);
const read = (rel) => fs.readFileSync(abs(rel), "utf8");
const exists = (rel) => fs.existsSync(abs(rel));

function sources() {
  const out = execFileSync("git", ["ls-files", "--cached", "--others", "--exclude-standard", "*.md"], {
    cwd: root,
    encoding: "utf8",
  });
  return [...new Set(out.split("\n").filter(Boolean))].filter((f) => m.isMirrorSource(f) && exists(f)).sort();
}

function mirrorFiles(dir = m.MIRROR_ROOT) {
  if (!exists(dir)) return [];
  return fs.readdirSync(abs(dir), { withFileTypes: true }).flatMap((entry) => {
    const rel = `${dir}/${entry.name}`;
    if (entry.isDirectory()) return mirrorFiles(rel);
    return entry.name.endsWith(".md") ? [rel] : [];
  });
}

function stateOf(source) {
  const mirror = m.mirrorPathFor(source);
  if (!exists(mirror)) return { source, mirror, state: "missing" };
  const text = read(mirror);
  const header = m.parseHeader(text);
  const sourceText = read(source);
  const fresh = header && header.hash === m.hashSource(sourceText);
  const sourceHeadings = m.headings(sourceText).length;
  const mirrorHeadings = m.headings(m.stripHeader(text)).length;
  return {
    source,
    mirror,
    state: fresh ? "ok" : "stale",
    headingsMatch: sourceHeadings === mirrorHeadings,
    sourceHeadings,
    mirrorHeadings,
  };
}

function status(json) {
  const all = sources();
  const rows = all.map(stateOf);
  const expected = new Set(all.map(m.mirrorPathFor));
  const orphans = mirrorFiles().filter((f) => !expected.has(f));
  if (json) {
    console.log(JSON.stringify({ rows, orphans }, null, 2));
    return;
  }
  for (const r of rows.filter((x) => x.state !== "ok" || !x.headingsMatch)) {
    const note = r.state !== "missing" && !r.headingsMatch ? ` (headings ${r.sourceHeadings} vs ${r.mirrorHeadings})` : "";
    console.log(`${r.state.padEnd(8)} ${r.source}${note}`);
  }
  for (const o of orphans) console.log(`orphan   ${o}`);
  const ok = rows.filter((r) => r.state === "ok").length;
  console.log(`\n${ok}/${rows.length} up to date, ${orphans.length} orphan(s)`);
}

// The body must be a fresh translation with links still relative to the source:
// rewriting an already stamped body would shift its links a second time.
function stamp(input, from) {
  const source = m.normalizeSource(input);
  const known = new Set(sources());
  if (source == null || !known.has(source)) throw new Error(`not a mirrorable source: ${input}`);
  const mirror = m.mirrorPathFor(source);
  const raw = from ? fs.readFileSync(path.resolve(from), "utf8") : exists(mirror) ? read(mirror) : null;
  if (raw == null) throw new Error(`nothing to stamp: write ${mirror} or pass --from`);
  if (m.parseHeader(raw)) {
    throw new Error(`${from ?? mirror} is already stamped; write a fresh translation (body only)`);
  }
  const body = raw.replace(/\r\n/g, "\n");
  const isMirrored = (p) => known.has(p) || [...known].some((s) => s.startsWith(`${p}/`));
  const mirrorTextOf = (target) => {
    if (target === source) return body;
    const file = m.mirrorPathFor(target);
    return exists(file) ? m.stripHeader(read(file)) : null;
  };
  const resolveAnchor = (target, anchor) =>
    exists(target) ? m.mapAnchor(anchor, read(target), mirrorTextOf(target)) : anchor;

  const linked = m.rewriteLinks(body, { source, mirror, isMirrored, resolveAnchor });
  fs.mkdirSync(path.dirname(abs(mirror)), { recursive: true });
  fs.writeFileSync(abs(mirror), m.buildHeader({ source, hash: m.hashSource(read(source)) }) + linked, "utf8");
  console.log(`stamped ${mirror}`);
}

function main(argv) {
  const [command, ...rest] = argv;
  const flag = (name) => rest.includes(name);
  const option = (name) => (rest.includes(name) ? rest[rest.indexOf(name) + 1] : undefined);
  if (command === "status") return status(flag("--json"));
  if (command === "stamp" && rest[0] && !rest[0].startsWith("--")) {
    return stamp(rest[0], option("--from"));
  }
  console.error("usage: ru-mirror.js status [--json] | stamp <source> [--from <file>]");
  process.exit(1);
}

try {
  main(process.argv.slice(2));
} catch (error) {
  console.error(error.message);
  process.exit(1);
}
