// The body of scripts/check-cs-limits.sh, which documents the flags, the exit codes and what this can't see.
// A tokenizer drops comments, strings and preprocessor lines; a walk over braces finds types, members and local functions.
import { execFileSync } from "node:child_process";
import { existsSync, readFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const toolkit = resolve(dirname(fileURLToPath(import.meta.url)), "..");

function fail(message) {
  console.error(`check-cs-limits: ${message}`);
  process.exit(2);
}

function limit(file, pattern) {
  const found = pattern.exec(readFileSync(join(toolkit, file), "utf8"));
  return found ? Number(found[1]) : fail(`no limit in ${file}`);
}

const LIMIT = {
  CA1502: limit("CodeMetricsConfig.txt", /^CA1502:\s*(\d+)/m),
  MA0051: limit(".editorconfig", /^MA0051\.maximum_lines_per_method\s*=\s*(\d+)/m),
  AW1005: limit("src/Aw.Analyzers/AwDiagnostics.cs", /MaxFileLines = (\d+)/),
  AW1006: limit("src/Aw.Analyzers/AwDiagnostics.cs", /MaxParameters = (\d+)/),
};

// ---- tokens ----

const PUNCTUATION = /\?\?=|\?\?|\?\.(?!\d)|=>|&&|\|\||::|==|!=|<=|>=|\+=|-=|\*=|\/=|%=|&=|\|=|\^=|<<|\+\+|--|->|\.\.|./y;
const WORD = /@?[\p{L}_][\p{L}\p{N}_]*|\d[\p{L}\p{N}_]*(?:\.\d[\p{L}\p{N}_]*)?/uy;

function tokenize(text) {
  const tokens = [];
  const skipping = []; // one entry per open #if: true once its first branch has ended
  let at = 0;
  let line = 1;
  const newlines = (to) => {
    for (; at < to; at++) if (text[at] === "\n") line++;
  };
  const until = (needle, from) => {
    const end = text.indexOf(needle, from);
    return end < 0 ? text.length : end + needle.length;
  };

  function quoted(open, dollars) {
    const quote = text[at];
    let quotes = 1;
    while (quote === '"' && text[at + quotes] === '"') quotes++;
    const raw = quotes >= 3;
    const verbatim = !raw && open.includes("@");
    at += raw ? quotes : 1;
    while (at < text.length) {
      const c = text[at];
      if (c === quote) {
        if (raw) {
          let n = 1;
          while (text[at + n] === quote) n++;
          at += n;
          if (n >= quotes) return;
        } else if (verbatim && text[at + 1] === quote) at += 2;
        else {
          at++;
          return;
        }
      } else if (c === "\\" && !raw && !verbatim) at += 2;
      else if (c === "{" && dollars > 0) {
        let n = 1;
        while (text[at + n] === "{") n++;
        at += n;
        if (raw ? n >= dollars : n % 2 === 1) code(true);
      } else {
        if (c === "\n") line++;
        at++;
      }
    }
  }

  // Reads code to the end of the file, or, inside an interpolation hole, to the brace that closes it.
  function code(hole) {
    let depth = 0;
    while (at < text.length) {
      const c = text[at];
      const next = text[at + 1];
      if (c === "\n") {
        line++;
        at++;
      } else if (/\s/.test(c)) at++;
      else if (c === "/" && next === "/") newlines(until("\n", at) - 1);
      else if (c === "/" && next === "*") newlines(until("*/", at + 2));
      else if (c === "#" && /(^|\n)[ \t\uFEFF]*$/.test(text.slice(Math.max(0, at - 80), at))) directive();
      else if (skipping.includes(true)) newlines(until("\n", at) - 1);
      else if (c === '"' || c === "'" || c === "$" || (c === "@" && (next === '"' || next === "$"))) {
        let open = "";
        while (text[at] === "$" || text[at] === "@") open += text[at++];
        tokens.push({ t: '""', line });
        quoted(open, open.split("$").length - 1);
      } else {
        WORD.lastIndex = at;
        PUNCTUATION.lastIndex = at;
        const t = (WORD.exec(text) ?? PUNCTUATION.exec(text))[0];
        if (hole) {
          if (t === "(" || t === "[" || t === "{") depth++;
          else if (depth > 0 && (t === ")" || t === "]" || t === "}")) depth--;
          else if (depth === 0 && t === "}") {
            while (text[at] === "}") at++;
            return;
          } else if (depth === 0 && t === ":") {
            newlines(until("}", at) - 1); // a format clause is not code
            continue;
          }
        }
        tokens.push({ t, line });
        at += t.length;
      }
    }
  }

  function directive() {
    const end = until("\n", at) - 1;
    const [, name, rest] = /^#\s*(\w+)(.*)/.exec(text.slice(at, end + 1)) ?? [];
    if (name === "if") skipping.push(false);
    else if (name === "elif" || name === "else") skipping[skipping.length - 1] = true;
    else if (name === "endif") skipping.pop();
    else if (name === "pragma") {
      const pragma = /warning\s+(disable|restore)\s+([^/]*)/.exec(rest);
      if (pragma) tokens.pragmas.push({ line, off: pragma[1] === "disable", ids: pragma[2].split(/[\s,]+/) });
    }
    newlines(end);
  }

  tokens.pragmas = [];
  code(false);
  return tokens;
}

// ---- structure ----

const OPEN = new Set(["(", "[", "{"]);
const CLOSE = new Set([")", "]", "}"]);
const MODIFIERS = new Set(("public private protected internal static async readonly ref virtual override abstract sealed " +
  "extern unsafe partial new required file volatile const").split(" "));
const NOT_A_TYPE = new Set(("new await return throw when and or not is as if else while for foreach switch using lock " +
  "fixed catch in out ref case goto yield nameof typeof sizeof default checked unchecked stackalloc with select from where").split(" "));
const isName = (t) => t !== undefined && /^@?[\p{L}_]/u.test(t);

function analyze(tokens) {
  const found = [];
  const tok = (i) => tokens[i]?.t;
  const match = [];
  const stack = [];
  tokens.forEach(({ t }, i) => {
    if (OPEN.has(t)) stack.push(i);
    else if (CLOSE.has(t) && stack.length) match[stack.pop()] = i;
  });
  const closing = (i) => match[i] ?? tokens.length - 1;

  // The index of the first `;` or `,` at depth 0 from i, or of the closer that ends the enclosing block.
  function end(i, stops = [";"]) {
    for (; i < tokens.length; i++) {
      const t = tok(i);
      if (OPEN.has(t)) i = closing(i);
      else if (CLOSE.has(t) || stops.includes(t)) return i;
    }
    return i;
  }

  function parameters(open) {
    const close = closing(open);
    if (close === open + 1) return 0;
    let count = 1;
    let angle = 0;
    for (let i = open + 1; i < close; i++) {
      const t = tok(i);
      if (OPEN.has(t)) i = closing(i);
      else if (t === "<") angle++;
      else if (t === ">") angle--;
      else if (t === "," && angle <= 0) count++;
    }
    return count;
  }

  function arity(open, name, line) {
    const count = parameters(open);
    if (count > LIMIT.AW1006) found.push({ line, rule: "AW1006", name, count, limit: LIMIT.AW1006 });
  }

  function isTernary(i) {
    const next = tok(i + 1);
    if ([">", ",", ")", "[", "]", ";", "?"].includes(next)) return false;
    if (isName(next) && [";", "=", ",", ")", "in", "{"].includes(tok(i + 2))) return false;
    let nested = 0;
    for (let j = i + 1; j < tokens.length; j++) {
      const t = tok(j);
      if (OPEN.has(t)) j = closing(j);
      else if (CLOSE.has(t) || t === ";") return false;
      else if (t === ":") {
        if (nested === 0) return true;
        nested--;
      } else if (t === "?" && ![">", ",", ")", "[", "]", ";"].includes(tok(j + 1))) nested++;
    }
    return false;
  }

  function complexity(from, to) {
    let n = 1;
    for (let i = from; i <= to; i++) {
      const t = tok(i);
      if (["if", "for", "foreach", "while", "&&", "||", "??", "?."].includes(t)) n++;
      else if (t === "case" && tok(i - 1) !== "goto") n++;
      else if (t === "default" && tok(i + 1) === ":" && [";", "{", "}", ":"].includes(tok(i - 1))) n++;
      else if (t === "?" && tok(i + 1) === "[" && tok(i + 2) !== "]") n++;
      else if (t === "?" && isTernary(i)) n++;
    }
    return n;
  }

  // The name in front of the `(` at open, past the type parameters of `Name<T>(`.
  function nameBefore(open) {
    let i = open - 1;
    if (tok(i) !== ">") return i;
    for (let angle = 0; i > 0; i--) {
      if (tok(i) === ">") angle++;
      else if (tok(i) === "<" && --angle === 0) break;
    }
    return i - 1;
  }

  function localFunctions(from, to) {
    for (let i = from; i < to; i++) {
      if (tok(i) !== "(") continue;
      const name = nameBefore(i);
      const type = tok(name - 1);
      const typed = [">", "]", "?", ")"].includes(type) || (isName(type) && !NOT_A_TYPE.has(type) && !MODIFIERS.has(type));
      const after = tok(closing(i) + 1);
      if (isName(tok(name)) && !NOT_A_TYPE.has(tok(name)) && !MODIFIERS.has(tok(name)) && typed && ["{", "=>", "where"].includes(after)) {
        arity(i, tok(name), tokens[name].line);
      }
    }
  }

  // A body is `{ ... }` or `=> ...;` starting at i. Returns the index of its last token.
  function body(i, name, line, extra = []) {
    const block = tok(i) === "{";
    const last = block ? closing(i) : end(i + 1) - 1;
    const lines = tokens[last].line - tokens[i].line;
    if (lines > LIMIT.MA0051) found.push({ line, rule: "MA0051", name, count: lines, limit: LIMIT.MA0051 });
    const count = extra.reduce((sum, [a, b]) => sum + complexity(a, b) - 1, complexity(i, last));
    if (count > LIMIT.CA1502) found.push({ line, rule: "CA1502", name, count, limit: LIMIT.CA1502 });
    localFunctions(i + 1, last);
    return block ? last : last + 1;
  }

  function accessors(open, owner) {
    const close = closing(open);
    let name = owner;
    for (let i = open + 1; i < close; i++) {
      const t = tok(i);
      if (t === "[") i = closing(i);
      else if (["get", "set", "init", "add", "remove"].includes(t)) name = i;
      else if (t === "{" || t === "=>") i = body(i, tok(name), tokens[name].line);
    }
    return close;
  }

  // Reads one declaration that starts at i inside a namespace or a type. Returns the index of its last token.
  function member(i, owner) {
    while (tok(i) === "[") i = closing(i) + 1;
    const start = i;
    let angle = 0;
    let params;
    let kind;
    for (; i < tokens.length; i++) {
      const t = tok(i);
      const before = tok(i - 1);
      if (t === "[" && before === "this") params = { open: i, name: i - 1 };
      if (t === "(" && !params && angle === 0 && i > start) {
        const operator = tokens.slice(start, i).findIndex((x) => x.t === "operator");
        if (operator >= 0) params = { open: i, name: start + operator };
        else if (before === ">" || (isName(before) && !MODIFIERS.has(before))) params = { open: i, name: nameBefore(i) };
      }
      if (t === "(" || t === "[") i = closing(i);
      else if (t === "<") angle++;
      else if (t === ">") angle--;
      else if (t === "where") angle = 0;
      else if (["class", "struct", "interface", "record", "enum"].includes(t) && !kind && ![":", ","].includes(before)) {
        kind = before === "record" ? "record" : t;
      } else if (["{", "=>", ";", "}"].includes(t) || (t === "=" && !tokens.slice(start, i).some((x) => x.t === "operator"))) break;
    }
    const stop = tok(i);
    if (stop === "}" || i >= tokens.length) return i;
    const header = new Set(tokens.slice(start, i).map((x) => x.t));
    if (header.has("namespace")) return i; // its braces hold more declarations, read by the caller's loop
    if (kind) {
      const primary = params && tokens[params.open].t === "(";
      if (primary && kind === "struct") arity(params.open, tok(params.name), tokens[params.name].line);
      if (stop !== "{") return end(i);
      if (kind !== "enum") members(i + 1, closing(i), kind);
      return closing(i);
    }
    if (stop === "=") return end(i);
    if (!params) {
      if (stop === "{") return accessors(i, i - 1);
      return stop === "=>" ? body(i, "get", tokens[i - 1].line) : i;
    }
    if (tok(params.open) === "[") {
      if (!header.has("override") && tok(params.open - 2) !== ".") arity(params.open, "this[]", tokens[params.name].line);
      return stop === "{" ? accessors(i, params.name) : stop === "=>" ? body(i, "get", tokens[params.name].line) : i;
    }
    const name = tok(params.name) === "operator" ? tok(params.open - 1) : tok(params.name);
    const line = tokens[params.name].line;
    let explicit = false;
    for (let j = start; j < params.open; j++) explicit ||= tok(j) === "." && tok(j + 1) === name;
    // A constructor has no return type: nothing but modifiers before its name. Classes' and records' are not AW1006's.
    const constructor = tokens.slice(start, params.name).every((x) => MODIFIERS.has(x.t));
    // A partial method is generated code in part ([LoggerMessage], [LibraryImport]): the analyzer passes over most.
    const inherited = header.has("override") || explicit || header.has("partial");
    if (!inherited && (!constructor || owner === "struct")) arity(params.open, name, line);
    if (stop === ";") return i;
    // `: base(...)` belongs to the constructor's complexity.
    return body(i, name, line, [[closing(params.open) + 1, i - 1]]);
  }

  // owner: the kind of the type these are members of, or undefined outside a type.
  function members(from, to, owner) {
    for (let i = from; i < to; i++) {
      if (tok(i) === "{" || tok(i) === "}" || tok(i) === ";") continue;
      i = member(i, owner);
    }
  }

  members(0, tokens.length);
  return found;
}

// ---- files ----

const args = process.argv.slice(2);
let changed = false;
let base;
let repo;
while (args.length) {
  const arg = args.shift();
  if (arg === "--changed") changed = true;
  else if (arg === "--base" && args.length) base = args.shift();
  else if (arg.startsWith("-") || repo !== undefined) fail("usage: check-cs-limits.sh [--changed [--base REF]] [REPO_DIR]");
  else repo = arg;
}
if (base !== undefined && !changed) fail("--base needs --changed");

const git = (cwd, ...rest) => execFileSync("git", ["-C", cwd, ...rest], { encoding: "utf8", maxBuffer: 1 << 28, stdio: ["ignore", "pipe", "ignore"] });
let root;
try {
  root = git(repo ?? toolkit, "rev-parse", "--show-toplevel").trim();
} catch {
  fail(`not a git checkout: ${repo}`);
}
const list = (...rest) => git(root, ...rest).split("\0").filter(Boolean);
let files;
if (changed) {
  let from;
  try {
    from = git(root, "merge-base", base ?? "origin/main", "HEAD").trim();
  } catch {
    fail(`no merge base with ${base ?? "origin/main"}`);
  }
  files = [...list("diff", "--name-only", "-z", "--diff-filter=d", from, "--", "*.cs"),
    ...list("ls-files", "-z", "--others", "--exclude-standard", "--", "*.cs")];
} else files = list("ls-files", "-z", "--", "*.cs");

const lines = [];
for (const file of files) {
  if (/\.(g|generated|designer)\.cs$/i.test(file) || !existsSync(join(root, file))) continue;
  const text = readFileSync(join(root, file), "utf8");
  if (/^\uFEFF?(\s*\/\/.*\n){0,4}\s*(\/\/|\/\*).*<auto-generated/.test(text)) continue;
  const tokens = tokenize(text);
  const found = analyze(tokens);
  const length = text.split("\n").length - (text.endsWith("\n") ? 1 : 0);
  if (length > LIMIT.AW1005) {
    found.push({ line: LIMIT.AW1005 + 1, rule: "AW1005", name: file.split("/").pop(), count: length, limit: LIMIT.AW1005 });
  }
  // The repo's own rules are not loaded for test projects, nor for the analyzers themselves (Directory.Build.targets).
  const own = !file.startsWith("tests/") && !file.startsWith("src/Aw.Analyzers/");
  for (const f of found.sort((a, b) => a.line - b.line)) {
    const pragma = tokens.pragmas.findLast((p) => p.line < f.line && p.ids.includes(f.rule));
    if ((own || !f.rule.startsWith("AW")) && !pragma?.off) lines.push(`${file}:${f.line}: ${f.rule} ${f.name} ${f.count} (${f.limit})`);
  }
}
if (lines.length) {
  console.error(lines.join("\n"));
  process.exitCode = 1;
}
