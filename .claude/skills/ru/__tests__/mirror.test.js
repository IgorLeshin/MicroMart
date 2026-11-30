const test = require("node:test");
const assert = require("node:assert/strict");

const {
  slugify,
  headings,
  mirrorPathFor,
  isMirrorSource,
  hashSource,
  buildHeader,
  parseHeader,
  stripHeader,
  rewriteLinks,
  mapAnchor,
} = require("../lib/mirror");

test("slugify follows GitHub rules for Latin and Cyrillic headings", () => {
  assert.equal(slugify("Delivery and consumers"), "delivery-and-consumers");
  assert.equal(slugify("Решения, которые нужно принять до старта фазы"), "решения-которые-нужно-принять-до-старта-фазы");
  assert.equal(slugify("Kubernetes (phase 5)"), "kubernetes-phase-5");
  assert.equal(slugify("`traceparent` in headers"), "traceparent-in-headers");
  assert.equal(slugify("Snake_case stays"), "snake_case-stays");
  assert.equal(slugify("Phase 6.1: manual UI"), "phase-61-manual-ui");
});

test("headings skips fenced code and numbers duplicate slugs", () => {
  const md = ["# Title", "", "## Step", "```", "# not a heading", "```", "## Step", "### Deep"].join("\n");
  assert.deepEqual(
    headings(md).map((h) => [h.level, h.text, h.slug]),
    [
      [1, "Title", "title"],
      [2, "Step", "step"],
      [2, "Step", "step-1"],
      [3, "Deep", "deep"],
    ],
  );
});

test("mirrorPathFor keeps the docs tree and parks other files under _repo", () => {
  assert.equal(mirrorPathFor("docs/02-roadmap.md"), "docs/.ru/02-roadmap.md");
  assert.equal(mirrorPathFor("docs/adr/0001-x.md"), "docs/.ru/adr/0001-x.md");
  assert.equal(mirrorPathFor("README.md"), "docs/.ru/_repo/README.md");
  assert.equal(mirrorPathFor("web/README.md"), "docs/.ru/_repo/web/README.md");
});

test("isMirrorSource takes Markdown only and never the mirror or raw prompt log", () => {
  assert.equal(isMirrorSource("docs/README.md"), true);
  assert.equal(isMirrorSource("CLAUDE.md"), true);
  assert.equal(isMirrorSource("docs/api/order.openapi.yaml"), false);
  assert.equal(isMirrorSource("docs/.ru/README.md"), false);
  assert.equal(isMirrorSource("docs/prompts/.raw/2026-11-29.md"), false);
  assert.equal(isMirrorSource(".claude/skills/ru/SKILL.md"), false);
});

test("hashSource ignores CRLF vs LF", () => {
  assert.equal(hashSource("a\r\nb\r\n"), hashSource("a\nb\n"));
  assert.notEqual(hashSource("a\nb\n"), hashSource("a\nc\n"));
});

test("header round-trips and strips cleanly", () => {
  const header = buildHeader({ source: "docs/02-roadmap.md", hash: "abc123" });
  const doc = header + "# Дорожная карта\n";
  assert.deepEqual(parseHeader(doc), { source: "docs/02-roadmap.md", hash: "abc123" });
  assert.equal(stripHeader(doc), "# Дорожная карта\n");
  assert.equal(parseHeader("# no header\n"), null);
  assert.equal(stripHeader("# no header\n"), "# no header\n");
});

test("stripHeader keeps the content when the banner is missing", () => {
  const doc = "<!-- ru-mirror source=docs/a.md sha256=abc -->\n# Заголовок\n\nТекст\n";
  assert.equal(stripHeader(doc), "# Заголовок\n\nТекст\n");
});

test("normalizeSource rejects paths that leave the repository or are not sources", () => {
  const { normalizeSource } = require("../lib/mirror");
  assert.equal(normalizeSource("./docs/a.md"), "docs/a.md");
  assert.equal(normalizeSource("docs\\adr\\x.md"), "docs/adr/x.md");
  assert.equal(normalizeSource("docs/a/../../README.md"), "README.md");
  assert.equal(normalizeSource("../outside.md"), null);
  assert.equal(normalizeSource("/etc/x.md"), null);
  assert.equal(normalizeSource("docs/.ru/x.md"), null);
  assert.equal(normalizeSource("docs/api/order.openapi.yaml"), null);
});

test("rewriteLinks points mirrored docs at the mirror and everything else at the real file", () => {
  const mirrored = new Set(["docs/adr/0001-x.md", "docs/README.md"]);
  const opts = { source: "docs/README.md", mirror: "docs/.ru/README.md", isMirrored: (p) => mirrored.has(p) };
  const body = [
    "[adr](adr/0001-x.md)",
    "[code](../src/Order/Order.Api/Program.cs)",
    "[contract](api/order.openapi.yaml)",
    "[web](https://example.com/a.md)",
    "[self](#раздел)",
    "```",
    "[fenced](../src/x.cs)",
    "```",
  ].join("\n");
  const out = rewriteLinks(body, opts).split("\n");
  assert.equal(out[0], "[adr](adr/0001-x.md)");
  assert.equal(out[1], "[code](../../src/Order/Order.Api/Program.cs)");
  assert.equal(out[2], "[contract](../api/order.openapi.yaml)");
  assert.equal(out[3], "[web](https://example.com/a.md)");
  assert.equal(out[4], "[self](#раздел)");
  assert.equal(out[6], "[fenced](../src/x.cs)");
});

test("rewriteLinks from a root file reaches the docs mirror and keeps anchors", () => {
  const opts = { source: "CLAUDE.md", mirror: "docs/.ru/_repo/CLAUDE.md", isMirrored: (p) => p === "docs/02-roadmap.md" };
  const out = rewriteLinks("[r](docs/02-roadmap.md#decisions) [s](.claude/settings.json)", opts);
  assert.equal(out, "[r](../02-roadmap.md#decisions) [s](../../../.claude/settings.json)");
});

test("rewriteLinks lets a resolver translate anchors", () => {
  const opts = {
    source: "docs/README.md",
    mirror: "docs/.ru/README.md",
    isMirrored: () => true,
    resolveAnchor: (target, anchor) => (anchor === "delivery" ? "доставка" : anchor),
  };
  assert.equal(rewriteLinks("[d](06-x.md#delivery) [o](#other)", opts), "[d](06-x.md#доставка) [o](#other)");
});

test("mapAnchor keeps a known anchor, maps an unknown one by heading position", () => {
  const source = "# Conventions\n## Envelope\n## Delivery and consumers\n";
  const mirror = "# Соглашения\n## Конверт\n## Доставка и потребители\n";
  assert.equal(mapAnchor("delivery-and-consumers", source, mirror), "доставка-и-потребители");
  assert.equal(mapAnchor("конверт", source, mirror), "конверт");
  assert.equal(mapAnchor("missing", source, mirror), "missing");
  assert.equal(mapAnchor("envelope", source, null), "envelope");
});

test("mapAnchor does not map by position when the heading counts differ", () => {
  const source = "# A\n## Extra\n## Delivery\n## Zed\n";
  const mirror = "# А\n## Доставка\n## Зет\n";
  assert.equal(mapAnchor("delivery", source, mirror), "delivery");
});
