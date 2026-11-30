// Pure logic for the Russian reading mirror (docs/.ru/, see ../SKILL.md and ADR-0023).
// The English file is the source of truth; its mirror carries the SHA-256 of the
// source it was translated from, so a stale translation is detected, not guessed.

const crypto = require("crypto");
const path = require("path").posix;

const MIRROR_ROOT = "docs/.ru";
const HEADER_PATTERN = /^<!-- ru-mirror source=(\S+) sha256=([0-9a-f]+) -->\r?\n/;
const BANNER_PATTERN = /^> Русская версия [^\n]*\r?\n(\r?\n)?/;
const LINK_PATTERN = /\]\(([^)\s]+)(\s+"[^"]*")?\)/g;
const FENCE_PATTERN = /^\s*(```|~~~)/;
const EXCLUDED_PREFIXES = [`${MIRROR_ROOT}/`, "docs/prompts/.raw/", ".claude/", "node_modules/"];

function slugify(text) {
  return text
    .trim()
    .toLowerCase()
    .replace(/[^\p{L}\p{N}\s_-]/gu, "")
    .replace(/\s/g, "-");
}

function headingText(raw) {
  return raw
    .replace(/\s+#+\s*$/, "")
    .replace(/\[([^\]]*)\]\([^)]*\)/g, "$1")
    .trim();
}

// Markdown lines with a flag for "inside a fenced code block".
function scanLines(md) {
  let fenced = false;
  return md.split("\n").map((line) => {
    const isFence = FENCE_PATTERN.test(line);
    const inCode = fenced || isFence;
    if (isFence) fenced = !fenced;
    return { line, inCode };
  });
}

function headings(md) {
  const seen = new Map();
  return scanLines(md.replace(/\r\n/g, "\n"))
    .filter(({ line, inCode }) => !inCode && /^#{1,6}\s/.test(line))
    .map(({ line }) => {
      const [, hashes, raw] = line.match(/^(#{1,6})\s+(.*)$/);
      const text = headingText(raw);
      const base = slugify(text);
      const count = seen.get(base) || 0;
      seen.set(base, count + 1);
      return { level: hashes.length, text, slug: count === 0 ? base : `${base}-${count}` };
    });
}

function isMirrorSource(file) {
  return file.endsWith(".md") && !EXCLUDED_PREFIXES.some((p) => file.startsWith(p));
}

function mirrorPathFor(source) {
  return source.startsWith("docs/")
    ? `${MIRROR_ROOT}/${source.slice("docs/".length)}`
    : `${MIRROR_ROOT}/_repo/${source}`;
}

function hashSource(text) {
  return crypto.createHash("sha256").update(text.replace(/\r\n/g, "\n"), "utf8").digest("hex");
}

function buildHeader({ source, hash }) {
  const link = path.relative(path.dirname(mirrorPathFor(source)), source);
  return (
    `<!-- ru-mirror source=${source} sha256=${hash} -->\n` +
    `> Русская версия [\`${source}\`](${link}). Источник истины — английский оригинал; ` +
    "этот файл генерируется командой `/ru`, вручную его не правят.\n\n"
  );
}

function parseHeader(text) {
  const match = text.match(HEADER_PATTERN);
  return match ? { source: match[1], hash: match[2] } : null;
}

// Drops the header comment and, if present, the banner paragraph after it.
function stripHeader(text) {
  if (!HEADER_PATTERN.test(text)) return text;
  const rest = text.replace(HEADER_PATTERN, "");
  return rest.replace(BANNER_PATTERN, "");
}

// A repo-relative source path, or null if it is not a mirrorable source.
function normalizeSource(input) {
  const posixPath = input.replace(/\\/g, "/");
  if (posixPath.startsWith("/") || /^[a-z]:/i.test(posixPath)) return null;
  const normalized = path.normalize(posixPath);
  if (normalized === ".." || normalized.startsWith("../")) return null;
  return isMirrorSource(normalized) ? normalized : null;
}

// Maps by heading position only when both documents have the same structure.
function mapAnchor(anchor, sourceMd, mirrorMd) {
  if (mirrorMd == null) return anchor;
  const mirrorSlugs = headings(mirrorMd).map((h) => h.slug);
  if (mirrorSlugs.includes(anchor)) return anchor;
  const sourceSlugs = headings(sourceMd).map((h) => h.slug);
  if (sourceSlugs.length !== mirrorSlugs.length) return anchor;
  const index = sourceSlugs.indexOf(anchor);
  return index >= 0 ? mirrorSlugs[index] : anchor;
}

function isExternal(target) {
  return /^[a-z][a-z0-9+.-]*:/i.test(target) || target.startsWith("/");
}

// Rewrites one link target written relative to `source` so it works from `mirror`.
function rewriteTarget(target, { source, mirror, isMirrored, resolveAnchor = (_t, a) => a }) {
  if (isExternal(target)) return target;
  const hashAt = target.indexOf("#");
  const rawPath = hashAt === -1 ? target : target.slice(0, hashAt);
  const anchor = hashAt === -1 ? null : decodeURIComponent(target.slice(hashAt + 1));
  if (rawPath === "") return `#${resolveAnchor(source, anchor)}`;

  const trailingSlash = rawPath.endsWith("/") ? "/" : "";
  const resolved = path.normalize(path.join(path.dirname(source), rawPath)).replace(/\/$/, "");
  const mirrored = isMirrored(resolved);
  const destination = mirrored ? mirrorPathFor(resolved) : resolved;
  const relative = path.relative(path.dirname(mirror), destination) || path.basename(destination);
  const suffix = anchor == null ? "" : `#${mirrored ? resolveAnchor(resolved, anchor) : anchor}`;
  return relative + trailingSlash + suffix;
}

function rewriteLinks(md, options) {
  return scanLines(md)
    .map(({ line, inCode }) =>
      inCode
        ? line
        : line.replace(LINK_PATTERN, (_all, target, title = "") => `](${rewriteTarget(target, options)}${title})`),
    )
    .join("\n");
}

module.exports = {
  MIRROR_ROOT,
  slugify,
  headings,
  isMirrorSource,
  normalizeSource,
  mirrorPathFor,
  hashSource,
  buildHeader,
  parseHeader,
  stripHeader,
  mapAnchor,
  rewriteLinks,
};
