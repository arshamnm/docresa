/**
 * Board structure gate — no dependencies. Run from the board folder: node gate.js
 * Renders screens.js through a stubbed DOM and checks structural invariants.
 *
 * Catches the failures a browser hides: a template that closes one wrapper too
 * many silently tears frames out of the gallery grid, drops chrome outside the
 * device shell, and lets absolute overlays anchor to the page. Tag counting
 * alone cannot see it — every tag is a <div> — so this checks WHERE things land.
 */
const path = require("path");
const fs = require("fs");

const VOID = new Set(["area","base","br","col","embed","hr","img","input","link","meta","param","source","track","wbr"]);
const fails = [];
const warns = [];

/* ---------- 1. render screens.js with a stubbed document ---------- */
let markup = null;
const mountNode = { set innerHTML(v) { markup = v; }, get innerHTML() { return markup; }, appendChild() {} };
global.window = global;
global.document = {
  readyState: "complete",
  addEventListener() {},
  getElementById: () => mountNode,
  querySelector: () => mountNode,
  querySelectorAll: () => [],
  createElement: () => ({ style: {}, setAttribute() {}, appendChild() {} }),
  body: mountNode,
};
try {
  require(path.resolve("./screens.js"));
} catch (e) {
  fails.push(`screens.js threw: ${e.message}`);
}
if (markup == null) fails.push("screens.js never set innerHTML on the mount node — nothing renders");

/* ---------- 2. parse into a tree ---------- */
function caption(html, idx) {
  const m = [...html.slice(0, idx).matchAll(/frame-cap[^>]*>([^<]{0,60})/g)].pop();
  return m ? `frame "${m[1].trim()}"` : "before the first frame";
}

function parse(html, label) {
  const root = { tag: "#root", cls: [], children: [], parent: null, depth: 0 };
  let cur = root;
  const re = /<!--[\s\S]*?-->|<(\/)?([a-zA-Z][\w:-]*)((?:'[^']*'|"[^"]*"|[^>'"])*)>/g;
  let m;
  while ((m = re.exec(html))) {
    if (m[0].startsWith("<!--")) continue;
    const [, close, rawTag, attrs = ""] = m;
    const tag = rawTag.toLowerCase();
    if (close) {
      if (VOID.has(tag)) continue;
      if (cur.tag === tag) { cur = cur.parent; continue; }
      let a = cur;
      while (a && a.tag !== tag) a = a.parent;
      if (a) {
        fails.push(`${label}: </${tag}> closes <${cur.tag}> implicitly at ${caption(html, m.index)} — unbalanced tags`);
        cur = a.parent;
      } else {
        fails.push(`${label}: stray </${tag}> with nothing open at ${caption(html, m.index)}`);
      }
    } else {
      const selfClose = /\/\s*$/.test(attrs) || VOID.has(tag);
      const c = attrs.match(/class\s*=\s*(?:"([^"]*)"|'([^']*)')/);
      const node = {
        tag, cls: (c ? c[1] ?? c[2] ?? "" : "").split(/\s+/).filter(Boolean),
        children: [], parent: cur, depth: cur.depth + 1, at: m.index,
      };
      if (node.cls.includes("frame-cap")) node.text = (html.slice(re.lastIndex).match(/^([^<]*)/) || [, ""])[1].trim();
      cur.children.push(node);
      if (!selfClose) cur = node;
    }
  }
  while (cur !== root) {
    fails.push(`${label}: <${cur.tag}${cur.cls[0] ? "." + cur.cls[0] : ""}> is never closed`);
    cur = cur.parent;
  }
  return root;
}

const walk = (n, fn) => { fn(n); n.children.forEach(c => walk(c, fn)); };
const all = (root, cls) => { const out = []; walk(root, n => n.cls.includes(cls) && out.push(n)); return out; };
const has = (n, cls) => { let p = n.parent; while (p) { if (p.cls.includes(cls)) return true; p = p.parent; } return false; };

/* ---------- 3. structural invariants ---------- */
if (markup) {
  const board = parse(markup, "board");
  const frames = all(board, "frame");
  const caps = all(board, "frame-cap");

  if (!frames.length) fails.push("board renders zero .frame elements");
  if (caps.length !== frames.length)
    fails.push(`${caps.length} captions but ${frames.length} .frame elements — frames were torn out of the tree`);

  // every frame must sit in the gallery grid, all at the same depth
  const label = f => {
    let out = null;
    walk(f, n => { if (!out && n.text) out = n.text; });
    return out ? `"${out}"` : "(unlabelled)";
  };
  const galleryClass = ["gallery", "board", "phone-grid"].find(c => all(board, c).length);
  const escaped = galleryClass ? frames.filter(f => !f.parent.cls.includes(galleryClass)) : [];
  if (escaped.length) {
    const i = frames.indexOf(escaped[0]);
    fails.push(
      `${escaped.length}/${frames.length} frames escaped .${galleryClass} (first: ${label(escaped[0])}, ` +
      `now inside .${escaped[0].parent.cls[0] || escaped[0].parent.tag}) — they render one per row. ` +
      `Look for an extra closing tag in the screen template ${i > 0 ? `for ${label(frames[i - 1])}` : "at the top of the list"}.`
    );
  }
  const depths = [...new Set(frames.map(f => f.depth))];
  if (depths.length > 1) fails.push(`.frame elements sit at mixed depths ${depths.join(", ")} — broken nesting`);

  // device shells
  const phones = all(board, "phone");
  const screens = all(board, "phone-screen");
  if (phones.length && phones.length !== screens.length)
    fails.push(`${phones.length} .phone vs ${screens.length} .phone-screen`);
  phones.forEach(p => {
    const inner = p.children.filter(c => c.cls.includes("phone-screen"));
    if (inner.length !== 1) fails.push(`a .phone has ${inner.length} direct .phone-screen children (expected 1)`);
  });

  // chrome + overlays must live inside the screen, never as siblings
  for (const cls of ["status", "app-body", "nav"])
    all(board, cls).forEach(n => {
      if (!has(n, "phone-screen"))
        fails.push(`.${cls} rendered outside .phone-screen — a wrapper was closed too early`);
    });
  for (const cls of ["toast", "sheet", "modal", "fab", "snackbar"])
    all(board, cls).forEach(n => {
      if (!has(n, "phone-screen"))
        fails.push(`.${cls} is outside .phone-screen — position:absolute will anchor to the page and span the whole viewport`);
    });

  console.log(`structure: ${frames.length} frames · ${phones.length} phones · ${screens.length} screens`);
}

/* ---------- 4. index.html + CSS invariants ---------- */
if (fs.existsSync("index.html")) {
  const html = fs.readFileSync("index.html", "utf8");
  parse(html.replace(/<!DOCTYPE[^>]*>/i, ""), "index.html");
  for (const href of [...html.matchAll(/href="(\.\/[^"]+\.css)"/g)].map(m => m[1])) {
    if (!fs.existsSync(href)) fails.push(`index.html links missing ${href}`);
    else if (fs.statSync(href).size < 50) warns.push(`${href} is nearly empty`);
  }
}

const css = ["app.css", "board.css"].filter(f => fs.existsSync(f)).map(f => fs.readFileSync(f, "utf8")).join("\n");
if (css) {
  // flex-column scroll containers must not let children shrink
  for (const m of css.matchAll(/\.([\w-]+)\s*\{([^}]*)\}/g)) {
    const [, cls, body] = m;
    const flexCol = /display:\s*flex/.test(body) && /flex-direction:\s*column/.test(body);
    if (flexCol && /overflow(-y)?:\s*(auto|scroll)/.test(body)) {
      const guard = new RegExp(`\\.${cls}\\s*>\\s*\\*[^{]*\\{[^}]*flex-shrink:\\s*0`);
      if (!guard.test(css))
        fails.push(`.${cls} is a scrolling flex column but has no ".${cls} > * { flex-shrink: 0 }" — image-only rows collapse to a sliver`);
    }
  }
  // absolute overlays need a positioned device shell
  if (/\.(toast|sheet|modal)[^{]*\{[^}]*position:\s*absolute/.test(css) &&
      !/\.phone-screen[^{]*\{[^}]*position:\s*relative/.test(css))
    fails.push("absolute overlays exist but .phone-screen has no position: relative");
}

/* ---------- report ---------- */
warns.forEach(w => console.log("warn:  " + w));
if (fails.length) {
  console.log(`\nSTRUCTURE GATE FAILED (${fails.length})`);
  [...new Set(fails)].forEach(f => console.log(" - " + f));
  process.exit(1);
}
console.log("structure gate OK");
