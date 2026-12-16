#!/usr/bin/env bash
# Every tracked .py under skills/ and bootstrap/ parses as Python 3.9, the default python3 on macOS (#4900). The
# skills run them as `python3 -I <script>`, so 3.10+ syntax breaks them there with a SyntaxError.
# Three checks per file: a real python3.9 compiles it when one is on PATH; ast.parse with feature_version=(3, 9)
# (match statements and other grammar the 3.9 parser lacks); and, on python 3.12+, a token scan for PEP 701 f-strings
# (the enclosing quote reused inside a replacement field, a backslash or a comment there, a line break inside a
# single-quoted f-string's field), which ast.parse accepts whatever feature_version says.
# Planted files prove each check fails on the construct it names.
# Run: bash scripts/tests/skills-py39.test.sh
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/../../scripts/lib/test-grep.sh"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
TMP="$(mktemp -d)"
trap 'find "$TMP" -delete 2>/dev/null || true' EXIT

fail() { echo "FAIL: $1"; exit 1; }

cat > "$TMP/py39check.py" <<'PY'
"""Print `<file>:<line>: <reason>` for every construct in the given files that Python 3.9 can't parse. Exit 1 on any."""
import ast, io, sys, tokenize

def pep701(path, src):
    if not hasattr(tokenize, "FSTRING_START"):
        return []  # before 3.12 the parser itself refuses these f-strings, so ast.parse already reported them
    out, stack = [], []  # stack: the quote of each open f-string
    for tok in tokenize.generate_tokens(io.StringIO(src).readline):
        if tok.type == tokenize.FSTRING_START:
            if stack and quote_of(tok.string) == stack[-1]:
                out.append((tok.start[0], "f-string reuses its enclosing quote (3.12+)"))
            stack.append(quote_of(tok.string))
        elif tok.type == tokenize.FSTRING_END:
            stack.pop()
        elif stack and tok.type != tokenize.FSTRING_MIDDLE:
            if tok.type == tokenize.STRING and quote_of(tok.string) in stack:
                out.append((tok.start[0], "f-string reuses its enclosing quote (3.12+)"))
            elif tok.type == tokenize.STRING and "\\" in tok.string:
                out.append((tok.start[0], "backslash inside an f-string expression (3.12+)"))
            elif tok.type == tokenize.COMMENT:
                out.append((tok.start[0], "comment inside an f-string expression (3.12+)"))
            elif tok.type == tokenize.NL and len(stack[-1]) == 1:
                out.append((tok.start[0], "line break inside a single-quoted f-string expression (3.12+)"))
    return out

def quote_of(text):
    body = text.lstrip("rRbBfFuU")
    return body[:3] if body[:3] in ('"""', "'''") else body[:1]

bad = 0
for path in sys.argv[1:]:
    src = open(path, encoding="utf-8").read()
    try:
        ast.parse(src, filename=path, feature_version=(3, 9))
    except SyntaxError as e:
        print(f"{path}:{e.lineno}: {e.msg}")
        bad += 1
        continue
    for line, reason in pep701(path, src):
        print(f"{path}:{line}: {reason}")
        bad += 1
sys.exit(1 if bad else 0)
PY

check() { # check <file...>: the 3.9 checks above; prints findings, fails on any
  local rc=0
  python3 -I "$TMP/py39check.py" "$@" || rc=1
  if command -v python3.9 > /dev/null; then
    local f
    for f in "$@"; do
      python3.9 -I -c 'import sys; compile(open(sys.argv[1], encoding="utf-8").read(), sys.argv[1], "exec")' "$f" || rc=1
    done
  fi
  return "$rc"
}

test_planted_constructs_are_caught() {
  printf 'x = {"a": 1}\nprint(f"{x["a"]}")\n' > "$TMP/quote.py"
  printf 'x = "a"\nprint(f"{x + \x27\\n\x27}")\n' > "$TMP/backslash.py"
  printf 'match 1:\n    case 1:\n        pass\n' > "$TMP/match.py"
  local f out
  for f in quote backslash match; do
    if out="$(python3 -I "$TMP/py39check.py" "$TMP/$f.py")"; then fail "planted $f.py passed the 3.9 check"; fi
    echo "$out" | has -F -e "$TMP/$f.py:" || fail "planted $f.py: no file:line finding: $out"
  done
  printf 'x = {"a": 1}\nprint(f"{x[\x27a\x27]}" f"""{x["a"]}""")\n' > "$TMP/ok.py"
  out="$(python3 -I "$TMP/py39check.py" "$TMP/ok.py")" || fail "3.9-valid f-strings were flagged: $out"
  echo "PASS: test_planted_constructs_are_caught"
}

test_skill_scripts_parse_as_39() {
  local files=()
  local f
  while IFS= read -r f; do files+=("$f"); done < <(git -C "$ROOT" ls-files 'skills/*.py' 'bootstrap/*.py')
  [ "${#files[@]}" -gt 0 ] || fail "no .py files found under skills/ or bootstrap/"
  local out
  out="$(cd "$ROOT" && check "${files[@]}" 2>&1)" || fail "3.10+ syntax in skill scripts:
$out"
  echo "PASS: test_skill_scripts_parse_as_39 (${#files[@]} files)"
}

test_planted_constructs_are_caught
test_skill_scripts_parse_as_39
