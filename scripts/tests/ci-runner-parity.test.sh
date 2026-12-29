#!/usr/bin/env bash
# The bash-tests job runs on macos-15 (bash 3.2, BSD sed/find/touch). Six suites passed on the Linux box and failed there (#2534):
# meta-hooks, check-skill-blocks, check-skill-requires, eval-av-fakes, heavy and install-cs. This test reproduces the runner's
# conditions on any box, in three parts:
#   1. a static scan of those suites (and the stubs they run) for what bash 3.2 or BSD tools reject;
#   2. the quick suites run with sed, touch and find that refuse the GNU-only forms the way the BSD ones do;
#   3. heavy and install-cs run on a PATH without setsid and timeout, which macOS doesn't ship (main f936ef2d13 on the runner:
#      heavy's perl fallback read `--expensive` as a perl switch, exit 25; install-cs's staged rows ran `timeout`, exit 127).
# Parts 4 and 5 (#2584, #2757) add the forms found on the runner since.
# Part 6 (#5193) runs hook-costs on bash 3.2 in Docker.
# Part 7 scans for a pipe into a grep that can report a hit as a miss under pipefail.
# A suite made portable passes every part on Linux and macOS alike; none of this weakens a suite's own assertions.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
SUITES="config/hooks/tests/meta-hooks.test.sh scripts/tests/check-skill-blocks.test.sh scripts/tests/check-skill-requires.test.sh scripts/tests/eval-av-fakes.test.sh scripts/tests/heavy.test.sh scripts/tests/install-cs.test.sh"
FILES="$SUITES $(cd "$ROOT" && ls evals/stubs/bin/* | tr '\n' ' ')"
FAILS=0
bad() { FAILS=$((FAILS + 1)); echo "FAIL: $1"; }
ok()  { echo "PASS: $1"; }

# On macOS (the CI runner) a condition parts 2-4 fake can be the box's own, and scripts/ci/bash-tests.sh already runs every suite
# below in its pool on that same PATH and TMPDIR scheme. A rerun under the faked condition then repeats that run: ~7 min of the
# serial phase on the runner (#4133). Each native_* is true only when the condition is real here, checked at run time; anything
# else (Linux, a GNU tool first on PATH, a timeout on PATH) keeps the rerun.
darwin() { [ "$(uname -s)" = Darwin ]; }
native_bsd_tools() { darwin && ! sed --version > /dev/null 2>&1 && ! touch --version > /dev/null 2>&1 && ! find --version > /dev/null 2>&1; }
native_no_setsid_timeout() { darwin && ! command -v setsid > /dev/null 2>&1 && ! command -v timeout > /dev/null 2>&1 && ! command -v gtimeout > /dev/null 2>&1; }
native_linked_tmp_bsd_wc() { local t="${TMPDIR:-/tmp}"; darwin && ! wc --version > /dev/null 2>&1 && [ "$(cd "$t" && pwd -P)" != "$(cd "$t" && pwd -L)" ]; }
native_skip() { echo "SKIP: $1 (native on this box; bash-tests.sh runs the suite itself)"; }

# MASK_AWK prints `FILE:LINE:code` for each line that still holds code (#5300). A comment is cut: a `#` that starts a
# word outside quotes, so `x=1  # declare -A m` is no hit. With -v quoted=1 the text inside single and double quotes
# on that line stops matching too: a space becomes `_`, and inside single quotes so does `$`. Code inside "$( ... )"
# and an expansion inside double quotes ("${v,,}") stay as they are, because bash runs them.
# The quote state goes on from line to line. A line that starts or ends inside an open quote gets only its comment cut:
# bash may run code there (`' "${v,,}"; awk '`, or SQL in a multi-line "..." string). So text inside a multi-line string is
# read as code and can be a false hit. A heredoc body is read as code too, for it often holds a script the runner executes.
# An apostrophe in one leaves the state wrong until the next quote, and then less is masked, never more. So after such a
# heredoc, a plain `echo "use declare -A here"` can be a false hit.
# Not seen with quoted=1: code that a quoted word on one line holds for another shell, as in `bash -c 'echo ${v,,}'`,
# `trap '...' EXIT` or `eval "declare -A m"`.
# -v fill=C masks with C instead of `_`. -v join=1 reads a line that ends in `\` or `||` together with the next one,
# under the first one's number.
MASK_AWK='
function mask(s, carry,    out, i, c, n, sp, top, prev, nx, st, dep) {
  n = length(s); sp = 0; if (carry) { sp = csp; for (i = 1; i <= sp; i++) { st[i] = cst[i]; dep[i] = cdep[i] } } out = ""; prev = " "
  for (i = 1; i <= n; i++) {
    c = substr(s, i, 1); nx = substr(s, i + 1, 1); top = (sp > 0) ? st[sp] : "code"
    if (top == "sq") {
      if (c == "\047") sp--
      else if (quoted && (c == " " || c == "\t" || c == "$")) c = fill
      out = out c; prev = "x"; continue
    }
    if (top == "asq") {
      if (c == "\\" && i < n) { out = out c nx; i++; continue }
      if (c == "\047") sp--
      else if (quoted && (c == " " || c == "\t" || c == "$")) c = fill
      out = out c; prev = "x"; continue
    }
    if (c == "\\" && i < n) { out = out c nx; i++; prev = "x"; continue }
    if (top == "dq") {
      if (c == "\"") sp--
      else if (c == "$" && nx == "(") { st[++sp] = "cmd"; dep[sp] = 0; out = out "$("; i++; prev = "("; continue }
      else if (c == "`") st[++sp] = "bq"
      else if (quoted && (c == " " || c == "\t")) c = fill
      out = out c; prev = "x"; continue
    }
    if (c == "#" && (prev == " " || prev == "\t")) break
    if (c == "$" && nx == "$") { out = out "$$"; i++; prev = "x"; continue } # the PID: a quote after it starts a plain string
    if (c == "$" && nx == "\047") { st[++sp] = "asq"; out = out c nx; i++; prev = "x"; continue }
    if (c == "\047") st[++sp] = "sq"
    else if (c == "\"") st[++sp] = "dq"
    else if (c == "`") { if (top == "bq") sp--; else st[++sp] = "bq" }
    else if (c == "$" && nx == "(") { st[++sp] = "cmd"; dep[sp] = 0; out = out "$("; i++; prev = "("; continue }
    else if (top == "cmd" && c == "(") dep[sp]++
    else if (top == "cmd" && c == ")") { if (dep[sp] == 0) sp--; else dep[sp]-- }
    out = out c; prev = c
  }
  if (carry) { csp = sp; for (i = 1; i <= sp; i++) { cst[i] = st[i]; cdep[i] = dep[i] }; return out }
  if (sp > 0 && quoted) { quoted = 0; out = mask(s); quoted = 1 }
  return out
}
BEGIN { if (fill == "") fill = "_" }
FNR == 1 { buf = ""; csp = 0 }
{
  if (buf == "") at = FNR
  line = buf $0; was = csp; mask($0, 1); q = quoted; if (was) quoted = 0; m = mask(line); quoted = q
  if (join && m ~ /\\$/) { buf = substr(line, 1, length(line) - 1) " "; next }
  if (join && m ~ /\|[ \t]*$/) { buf = m " "; next }
  buf = ""
  if (m ~ /[^ \t]/) print FILENAME ":" at ":" m
}'
# mask_files AWK_ARG... -- FILE...: MASK_AWK over the files. A file that is gone (tracked, deleted, not committed yet) is left
# out, because awk stops at a file it can't open and never reads the ones after it. When awk fails, a line `MASK-FAILED ...`
# follows the code that it printed, and both scans print that line as a hit.
mask_files() {
  local args=() files=() f rc=0
  while [ "$1" != -- ]; do args+=("$1"); shift; done
  shift
  for f in "$@"; do [ ! -f "$f" ] || files+=("$f"); done
  [ "${#files[@]}" -gt 0 ] || return 0
  awk "${args[@]}" "$MASK_AWK" "${files[@]}" 2> /dev/null || { rc=$?; echo "MASK-FAILED: awk exit $rc, the scan did not read every file"; }
}
# scan_hits ERE QUOTED FILE...: the `FILE:LINE:code` lines whose code matches ERE (QUOTED: 1 also masks quoted text)
scan_hits() {
  local re="$1" quoted="$2"
  shift 2
  [ "$#" -gt 0 ] || return 0
  mask_files -v quoted="$quoted" -- "$@" | grep -E -- "^MASK-FAILED|$re" || true
}
# scan LABEL ERE [QUOTED]: no code line of FILES matches ERE
scan() {
  local label="$1" re="$2" hits
  # shellcheck disable=SC2086  # FILES is a space-separated list of tracked paths
  hits="$(cd "$ROOT" && scan_hits "$re" "${3:-0}" $FILES)"
  if [ -n "$hits" ]; then bad "$label"; printf '%s\n' "$hits" | sed 's/^/      | /'; else ok "$label"; fi
}

scan "bash 3.2 has no mapfile or readarray (stubs/bin/bun line 29 on the runner)" '\b(mapfile|readarray)\b'
scan "bash 3.2 has no BASHPID (heavy.test.sh line 54: unbound variable)" '\$\{?BASHPID'
scan "bash 3.2 reads a brace inside \${var:-...} differently (check-skill-blocks 'valid manifest': the aw-result JSON broke)" '\$\{[0-9A-Za-z_]+:-\{'
scan "BSD sed reads the next argument of a bare -i as the backup suffix (sed: invalid command code)" 'sed[[:space:]]+(-[A-Za-z]+[[:space:]]+)*-i[[:space:]]'
scan "BSD find has no -printf (install-cs.test.sh: the staged-scripts rows ran /heavy, exit 127)" 'find[[:space:]].*-printf'
scan "BSD touch has no -d 'N seconds ago' (meta-hooks: out of range or illegal time specification)" 'touch[[:space:]]+-d[[:space:]]'

# BSD sed wants a `;` (or a line end) between a command and the `}` that closes its block. This one reads every tracked script, not only FILES: the UI
# fixture is run by suites the list does not hold. It sees a block on one line in single quotes whose last command is one letter.
SED_BLOCK="sed .*'(\\$|[^']*([]/0-9!]|[^\"']\\$))\\{ *[^}']*[dpqDPxhHgGn=]\\}"
sed_label="BSD sed refuses a command right before } (sindri-ui-fixture 'projects': extra characters at the end of p command)"
# A `{word}` that an s command looks for is text, not a block (`s/{branch}/x/`), so it is masked before the rule reads
# the line. The `s` starts the script or follows a `;` or a space: in the address `/hosts/{p}` it does neither.
sed_blocks() { sed "s#\\([';[:space:]]\\)s/{[A-Za-z0-9_]*}#\\1s/WORD#g" | grep -E "$SED_BLOCK"; }
if sed_blocks > /dev/null <<< "sed -n '/^a:/,/^[^ ]/{/^ /p}' f" && sed_blocks > /dev/null <<< "sed '\${d}' f" &&
  sed_blocks > /dev/null <<< "sed -n '/^hosts/{p}' f" && sed_blocks > /dev/null <<< "sed 's/{a}/b/;/x/{p}' f" &&
  ! sed_blocks > /dev/null <<< "sed -n '/^a:/,/^[^ ]/{/^ /p;}' f" && ! sed_blocks > /dev/null <<< "sed 's/^/  /' \"\${TMPDIR:-/tmp}/x.diff}\"" &&
  ! sed_blocks > /dev/null <<< "sed -e 's/{branch}/feat\\/x/g' -e 's/{base}/main/g'"; then
  ok "the rule for sed blocks tells a bad one from a good one"
else
  bad "the rule for sed blocks tells a bad one from a good one"
fi
hits="$(cd "$ROOT" && git ls-files -- '*.sh' ':!scripts/tests/ci-runner-parity.test.sh' | tr '\n' '\0' | xargs -0 grep -nE "$SED_BLOCK" 2> /dev/null | sed_blocks)"
if [ -n "$hits" ]; then bad "$sed_label"; printf '%s\n' "$hits" | sed 's/^/      | /'; else ok "$sed_label"; fi

# Part 2: sed, touch and find that refuse the GNU-only forms, first on PATH for the quick suites.
SHIM="$(mktemp -d)"
NOTOOLS="$(mktemp -d)"
trap 'rm -f "$SHIM/sed" "$SHIM/touch" "$SHIM/find" "$SHIM/check-case-in-cmdsub.py"; rmdir "$SHIM"; find "$NOTOOLS" -type l -delete; rmdir "$NOTOOLS"' EXIT
real_sed="$(command -v sed)"; real_touch="$(command -v touch)"; real_find="$(command -v find)"
cat > "$SHIM/sed" <<SH
#!/bin/bash
# BSD sed: a bare -i takes the next word as its backup suffix, so \`sed -i EXPR FILE\` reads EXPR as the suffix.
for a in "\$@"; do case "\$a" in -i) echo "sed: 1: invalid command code f" >&2; exit 1 ;; esac; done
exec "$real_sed" "\$@"
SH
cat > "$SHIM/touch" <<SH
#!/bin/bash
for a in "\$@"; do case "\$a" in -d) echo "touch: out of range or illegal time specification: YYYY-MM-DDThh:mm:SS[.frac][tz]" >&2; exit 1 ;; esac; done
exec "$real_touch" "\$@"
SH
cat > "$SHIM/find" <<SH
#!/bin/bash
for a in "\$@"; do case "\$a" in -printf) echo "find: -printf: unknown primary or operator" >&2; exit 1 ;; esac; done
exec "$real_find" "\$@"
SH
chmod +x "$SHIM/sed" "$SHIM/touch" "$SHIM/find"

for s in scripts/tests/check-skill-requires.test.sh scripts/tests/check-skill-blocks.test.sh scripts/tests/eval-av-fakes.test.sh config/hooks/tests/meta-hooks.test.sh scripts/tests/meta-start-lock-guard.test.sh config/hooks/tests/hook-costs.test.sh; do
  if native_bsd_tools; then native_skip "$s with BSD-style sed, touch and find"; continue; fi
  if out="$(cd "$ROOT" && env -u AW_META_LANE -u AW_META_TEAM -u TMUX PATH="$SHIM:$PATH" bash "$s" 2>&1)"; then
    ok "$s passes with BSD-style sed, touch and find"
  else
    bad "$s fails with BSD-style sed, touch and find"
    printf '%s\n' "$out" | grep -E 'FAIL|not ok|invalid command|illegal time' | head -5 | sed 's/^/      | /'
  fi
done

# Part 3: every tool on PATH but setsid, timeout and gtimeout, linked into one folder that is the whole PATH.
IFS=: read -r -a path_dirs <<< "$PATH"
for d in "${path_dirs[@]}"; do
  [ -d "$d" ] || continue
  for t in "$d"/*; do
    n="${t##*/}"
    case "$n" in setsid|timeout|gtimeout) continue ;; esac
    if [ -x "$t" ] && [ ! -d "$t" ] && [ ! -e "$NOTOOLS/$n" ]; then ln -s "$t" "$NOTOOLS/$n"; fi
  done
done
for s in scripts/tests/heavy.test.sh scripts/tests/install-cs.test.sh; do
  if native_no_setsid_timeout; then native_skip "$s without setsid and timeout on PATH"; continue; fi
  if out="$(cd "$ROOT" && env -u AW_META_LANE -u AW_META_TEAM -u TMUX PATH="$NOTOOLS" bash "$s" 2>&1)"; then
    ok "$s passes without setsid and timeout on PATH"
  else
    bad "$s fails without setsid and timeout on PATH"
    printf '%s\n' "$out" | grep -E 'not ok|command not found|Unrecognized switch' | head -5 | sed 's/^/      | /'
  fi
done

# Part 4 (#2584): three more suites failed on the runner, each from one macOS difference reproduced here.
# 4a / 5a. bash 3.2 ends a command substitution at the `)` of ANY bare case pattern inside `$(...)` — direct `$(case ...)`,
#     a later arm after `;;`, nested `$(echo $(for ...; do case ...))` (setup.sh:246), after a pipeline/loop
#     (skill-packs.test.sh:27), or across multiple lines (launcher-lib.sh:337). `bash -n` misses it because bash 3.2 defers
#     parsing `$(...)` inside double quotes until runtime. A single-pass lexer checks every tracked `.sh` (and extensionless
#     bash script) and first proves itself against planted bad and good samples.
cat > "$SHIM/check-case-in-cmdsub.py" <<'PY'
import os, subprocess, sys

root = sys.argv[1]

def scan_source(src):
    lines = src.splitlines()
    hits = []
    stack = []  # 'dq', 'param', 'cmd', 'arith', 'paren', 'case_hdr', 'case_pat', 'case_pat_p', 'case_body'
    pending_heredocs = []  # (delim, strip_tabs)
    idx, n, ln = 0, len(src), 1
    prev_word = ""

    while idx < n:
        c = src[idx]
        if c == "\n":
            ln += 1
            idx += 1
            prev_word = ""
            while pending_heredocs:
                delim, strip_tabs = pending_heredocs.pop(0)
                while idx < n:
                    nl = src.find("\n", idx)
                    if nl == -1:
                        line_str = src[idx:]
                        idx = n
                    else:
                        line_str = src[idx:nl]
                        idx = nl + 1
                        ln += 1
                    chk = line_str.lstrip("\t") if strip_tabs else line_str
                    if chk == delim:
                        break
            continue

        if c == "\\" and idx + 1 < n:
            if src[idx + 1] == "\n":
                ln += 1
            idx += 2
            continue

        top = stack[-1] if stack else None
        if top == "dq":
            if c == '"':
                stack.pop()
                idx += 1
                continue
            if c == "$" and idx + 1 < n and src[idx + 1] == "(":
                if idx + 2 < n and src[idx + 2] == "(":
                    stack.append("arith")
                    idx += 3
                else:
                    stack.append("cmd")
                    prev_word = ""
                    idx += 2
                continue
            if c == "$" and idx + 1 < n and src[idx + 1] == "{":
                stack.append("param")
                idx += 2
                continue
            idx += 1
            continue

        if top == "param":
            if c == "}":
                stack.pop()
                idx += 1
                continue
            if c == '"':
                stack.append("dq")
                idx += 1
                continue
            if c == "'":
                idx += 1
                while idx < n and src[idx] != "'":
                    if src[idx] == "\n":
                        ln += 1
                    idx += 1
                if idx < n:
                    idx += 1
                continue
            if c == "$" and idx + 1 < n and src[idx + 1] == "(":
                if idx + 2 < n and src[idx + 2] == "(":
                    stack.append("arith")
                    idx += 3
                else:
                    stack.append("cmd")
                    prev_word = ""
                    idx += 2
                continue
            if c == "$" and idx + 1 < n and src[idx + 1] == "{":
                stack.append("param")
                idx += 2
                continue
            idx += 1
            continue

        if c == "'":
            idx += 1
            while idx < n and src[idx] != "'":
                if src[idx] == "\n":
                    ln += 1
                idx += 1
            if idx < n:
                idx += 1
            prev_word = ""
            continue

        if c == "$" and idx + 1 < n and src[idx + 1] == "'":
            idx += 2
            while idx < n and src[idx] != "'":
                if src[idx] == "\\" and idx + 1 < n:
                    if src[idx + 1] == "\n":
                        ln += 1
                    idx += 2
                    continue
                if src[idx] == "\n":
                    ln += 1
                idx += 1
            if idx < n:
                idx += 1
            prev_word = ""
            continue

        if c == "#" and (idx == 0 or src[idx - 1] in " \t\n;(&|"):
            nl = src.find("\n", idx)
            if nl == -1:
                break
            idx = nl
            continue

        if c == "<" and idx + 2 < n and src[idx + 1] == "<" and src[idx + 2] == "<":
            idx += 3
            prev_word = ""
            continue

        if c == "<" and idx + 1 < n and src[idx + 1] == "<":
            j = idx + 2
            strip_tabs = False
            if j < n and src[j] == "-":
                strip_tabs = True
                j += 1
            while j < n and src[j] in " \t":
                j += 1
            q = None
            if j < n and src[j] in ("'", '"', "\\"):
                q = src[j]
                j += 1
            dstart = j
            while j < n and src[j] not in " \t\n;|&;()<>":
                if q in ("'", '"') and src[j] == q:
                    break
                j += 1
            delim = src[dstart:j]
            if q in ("'", '"') and j < n and src[j] == q:
                j += 1
            if delim:
                pending_heredocs.append((delim, strip_tabs))
                idx = j
                continue

        if c == '"':
            stack.append("dq")
            idx += 1
            continue

        if c == "$" and idx + 1 < n and src[idx + 1] == "{":
            stack.append("param")
            idx += 2
            continue

        if c == "$" and idx + 1 < n and src[idx + 1] == "(":
            if idx + 2 < n and src[idx + 2] == "(":
                stack.append("arith")
                idx += 3
            else:
                stack.append("cmd")
                prev_word = ""
                idx += 2
            continue

        if c == "(":
            if top == "case_pat":
                stack[-1] = "case_pat_p"
            else:
                stack.append("paren")
            prev_word = ""
            idx += 1
            continue

        if c == ")":
            if top == "arith" and idx + 1 < n and src[idx + 1] == ")":
                stack.pop()
                idx += 2
                continue
            if top == "case_pat_p":
                stack[-1] = "case_body"
                prev_word = ""
                idx += 1
                continue
            if top == "case_pat":
                if "cmd" in stack:
                    hits.append((ln, lines[ln - 1].strip()))
                stack[-1] = "case_body"
                prev_word = ""
                idx += 1
                continue
            if top in ("paren", "cmd"):
                stack.pop()
                prev_word = ""
                idx += 1
                continue
            idx += 1
            continue

        if c == ";" and idx + 1 < n and src[idx + 1] in (";", "&"):
            if top == "case_body":
                stack[-1] = "case_pat"
                prev_word = ""
                idx += 2
                continue

        if c in " \t":
            idx += 1
            continue

        if c in ";&|{}":
            prev_word = ""
            idx += 1
            continue

        if c.isalpha() or c == "_":
            j = idx
            while j < n and (src[j].isalnum() or src[j] == "_"):
                j += 1
            word = src[idx:j]
            boundary_before = idx == 0 or src[idx - 1] in " \t\n;(&|{"
            boundary_after = j == n or src[j] in " \t\n;|&)"
            if boundary_before and boundary_after:
                if word == "case" and prev_word != "for" and top not in ("case_hdr", "case_pat", "case_pat_p"):
                    stack.append("case_hdr")
                elif word == "in" and top == "case_hdr":
                    stack[-1] = "case_pat"
                elif word == "esac" and top in ("case_pat", "case_body"):
                    stack.pop()
                prev_word = word
            else:
                prev_word = ""
            idx = j
            continue

        prev_word = ""
        idx += 1

    return hits

# Self-check: every planted bad shape must be caught, and valid shapes must pass.
planted_bad = [
    ("direct bare arm", 'x="$(case "$a" in a) echo 1 ;; esac)"\n'),
    ("bare second arm", 'x="$(case "$a" in (a) echo 1 ;; *) echo 2 ;; esac)"\n'),
    ("nested for+case", 'x="$(echo $(for p in a; do case " $a " in *" $p "*) echo "$p" ;; esac; done))"\n'),
    ("loop+case in pipeline", 'x="$(cd / && for d in */; do case "$d" in _*) ;; *) echo "$d" ;; esac; done | sort)"\n'),
    ("multiline while+case", 'x="$(echo a | while read -r l; do\n  case "$l" in a*|b*) echo "$l" ;; esac\ndone)"\n'),
    ("multiline after here-string", 'y="$(cat <<< "$z")"\nx="$(echo a | while read -r l; do\n  case "$l" in a*|b*) echo "$l" ;; esac\ndone)"\n'),
]
for label, snippet in planted_bad:
    if not scan_source(snippet):
        print("SELF-CHECK FAILED: missed planted " + label)
        sys.exit(1)

planted_ok = [
    ("parenthesized arms", 'x="$(case "$a" in (a) echo 1 ;; (*) echo 2 ;; esac)"\n'),
    ("top-level case", 'case "$a" in a) echo 1 ;; *) echo 2 ;; esac\n'),
    ("for loop variable named case", 'for case in a b; do echo "$(echo "$case")"; done\n'),
    ("heredoc inside quotes", 'H="cat <<\'EOF\'\ncase x in a) ;; esac\nEOF"\nx="$(echo "$H")"\n'),
]
for label, snippet in planted_ok:
    got = scan_source(snippet)
    if got:
        print("SELF-CHECK FAILED: false positive on " + label + ": " + str(got))
        sys.exit(1)

all_tracked = subprocess.check_output(["git", "-C", root, "ls-files"], text=True).splitlines()
targets = []
for rel in all_tracked:
    if rel == "scripts/tests/ci-runner-parity.test.sh":
        continue
    full = os.path.join(root, rel)
    if not os.path.isfile(full):
        continue
    if rel.endswith(".sh"):
        targets.append(rel)
    else:
        try:
            with open(full, "rb") as fp:
                head = fp.read(64)
            if head.startswith(b"#!") and b"bash" in head:
                targets.append(rel)
        except OSError:
            pass

findings = []
for rel in targets:
    with open(os.path.join(root, rel), "r", encoding="utf-8", errors="ignore") as fp:
        for ln, text in scan_source(fp.read()):
            findings.append("%s:%d: %s" % (rel, ln, text))

if findings:
    print("\n".join(findings))
    sys.exit(1)
PY
if out="$(python3 -I "$SHIM/check-case-in-cmdsub.py" "$ROOT" 2>&1)"; then
  ok "bash 3.2 ends \$( ) at any bare case pattern's ) (move case out of \$( ) or write (pattern))"
else
  bad "bash 3.2 ends \$( ) at any bare case pattern's ) (move case out of \$( ) or write (pattern))"
  printf '%s\n' "$out" | sed 's/^/      | /'
fi
rm -f "$SHIM/check-case-in-cmdsub.py"
# Part 5 (#2757): more forms that passed on Linux and failed on the runner, scanned over every tracked .sh but this one.
FILES="$(cd "$ROOT" && git ls-files '*.sh' | grep -v '^scripts/tests/ci-runner-parity.test.sh$' | tr '\n' ' ')"
#    Extensionless bash scripts too (evals/stubs/bin/*, scripts/serena-docker): a tracked file with no dot in its name
#    whose #! line names bash, the same pick as 4a's python.
FILES="$FILES$(cd "$ROOT" && git ls-files | awk -F/ '$NF !~ /[.[:space:]]/' | while IFS= read -r f; do
  [ -f "$f" ] && [[ "$(head -n 1 "$f" 2> /dev/null | tr -d '\0')" == '#!'*bash* ]] && printf '%s ' "$f"; done)"
# 5b. touch -d in any suite, unless the line falls back to touch -t: the file keeps today's time, so
#     an "old" lock or guard stays young. The Part 1 scan covers only its own suite list.
hits="$(cd "$ROOT" && for f in $FILES; do grep -nE -- 'touch[[:space:]]+-d[[:space:]]' "$f" 2> /dev/null | grep -vE '^[0-9]+:[[:space:]]*#' | grep -v 'touch -t' | sed "s|^|$f:|"; done)"
if [ -n "$hits" ]; then bad "BSD touch has no -d 'N minutes ago' in any suite (add a touch -t fallback)"; printf '%s\n' "$hits" | sed 's/^/      | /'
else ok "BSD touch has no -d 'N minutes ago' in any suite (add a touch -t fallback)"; fi
# 5c. BSD wc pads its count ("       1"), so "$(wc -l <f)" = 1 is false there (skill-evals: "calls: alpha-natural-1").
scan "BSD wc pads counts: compare \$(wc ...) as a string only after tr -d ' '" 'wc -[lcw][^|)]*\)" *(!=|=) '
# 5f (#5193). bash 3.2 has no associative arrays (size-gate.sh:40 on the runner: "declare: -A: invalid option", so
#     review-scripts.test.sh exited 2) and no case-changing expansions (${var,,} / ${var^^}: "bad substitution").
#     The -A flag may sit among other flags (declare -A -g m, local -gA m) and after any non-word byte ($(declare -A m));
#     a name must follow, so a grep pattern like meta-launch.test.sh's 'declare -A|' is no hit. The name may be quoted or a
#     variable (declare -A "$n"), and a -- may stand before it (#5343).
ASSOC_RE='(^|[^A-Za-z0-9_-])(declare|local|typeset|readonly)([[:space:]]+-[A-Za-z]+)*[[:space:]]+-[A-Za-z]*A[A-Za-z]*([[:space:]]+-[A-Za-z]+)*([[:space:]]+--)?[[:space:]]+["'"'"']?[A-Za-z_$]'
#     Any , or ^ right after the name: ${v,,}, ${v,,pattern}, ${v^^[a-z]}, ${1,,}, ${@^^}, ${!ref,,}, ${a[i],}.
#     A subscript may hold one more pair of brackets, ${a[${b[0]}],,} (#5343); a regex can't count, so a third level is missed.
#     Also the @ forms (#5300): ${v@U}, ${v@L}, ${v@u}, and ${v@Q} and its kind. bash 3.2 has none of them.
CASE_RE='\$\{!?([A-Za-z_][A-Za-z0-9_]*|[0-9]+|[@*])(\[([^][]|\[[^][]*\])*\])?(,|\^|@[A-Za-z]\})'
#     The two scans first prove themselves on planted lines (#5300): comments and quoted text are no hit, every
#     bad form is one.
SAMPLES="$(mktemp -d)"
cat > "$SAMPLES/comment.sh" <<'SAMPLE'
x=1  # declare -A m
y=2 # ${v,,} and ${v@U}
	# local -A map
SAMPLE
cat > "$SAMPLES/quoted.sh" <<'SAMPLE'
echo "use declare -A here"
printf '%s\n' 'local -A map'
bad "bash 3.2 has no declare -A m"
echo 'write ${v,,} or ${v@U}'
n="${#arr[@]} ${arr[@]} ${v#x} $#"
SAMPLE
cat > "$SAMPLES/ansi.sh" <<'SAMPLE'
a=$'it\'s'
echo "use declare -A here"
SAMPLE
cat > "$SAMPLES/ansi-bad.sh" <<'SAMPLE'
a=$'it\'s'; declare -A m
b="$'"; c=${v,,}; d="'"'"'
p=$$'\'; declare -A m; q="'" # "
SAMPLE
cat > "$SAMPLES/at.sh" <<'SAMPLE'
u=${v@U}
l="${v@L}"
c=${v@u}
SAMPLE
cat > "$SAMPLES/bad.sh" <<'SAMPLE'
declare -A m
declare -A -g m
local -gA m
x="$(declare -A m; echo "${!m[@]}")"
echo 'a b' && typeset -A t
echo "${v,,}"
y=${v^^}
z="it is ${1,,} # no comment"
w=${a[i],}
t=${v,,pattern}${@^^}${!ref,,}
SAMPLE
cat > "$SAMPLES/after-quote.sh" <<'SAMPLE'
echo "x # y"; declare -A m
SAMPLE
# The line that closes a multi-line string: what follows the quote is code (an awk program, then "${config,,}").
cat > "$SAMPLES/close-quote.sh" <<'SAMPLE'
awk '
  { print }
' "${v,,}" > "$tmp"
msg="one
two"; declare -A m
SAMPLE
# Lines inside a multi-line string whose own quotes come out even: SQL in double quotes, and one awk program after another.
cat > "$SAMPLES/inside-quote.sh" <<'SAMPLE'
sql="INSERT INTO t
  VALUES ('${v,,}', 'x')
  ON CONFLICT DO NOTHING"
awk '
  { print }
' "${v,,}"; awk '
  { print }
' "$f"
SAMPLE
# sample LABEL FILE WANT: the two scans together hit WANT lines of FILE
sample() {
  local got
  got="$({ scan_hits "$ASSOC_RE" 1 "$SAMPLES/$2"; scan_hits "$CASE_RE" 1 "$SAMPLES/$2"; } | cut -d: -f1,2 | sort -u | grep -c . || true)"
  if [ "$got" = "$3" ]; then ok "$1"; else bad "$1 (hit $got lines of $2, want $3)"; fi
}
sample "the 5f scans skip a trailing comment (x=1  # declare -A m)" comment.sh 0
sample "the 5f scans skip quoted text on one line (echo \"use declare -A here\", 'write \${v,,}')" quoted.sh 0
sample "the case-change scan hits \${v@U}, \${v@L} and \${v@u}" at.sh 3
sample "the 5f scans read \$'it\\'s' as one closed string, so quoted text on a later line is skipped" ansi.sh 0
sample "the 5f scans hit code after \$'it\\'s', after a \$' inside double quotes and after \$\$'...'" ansi-bad.sh 3
sample "the 5f scans still hit every planted bad form" bad.sh 10
sample "a declare -A after a quoted string on the same line still hits" after-quote.sh 1
sample "code after the quote that closes a multi-line string still hits" close-quote.sh 2
sample "live code on a line that starts inside a multi-line string still hits, also when its quotes come out even" inside-quote.sh 2
# Each scan alone on the forms that its first, narrower regex missed (#5343), so narrowing it again turns a row red.
cat > "$SAMPLES/wide-assoc.sh" <<'SAMPLE'
declare -A -g m
declare -g -A m
x="$(declare -A m)"
(typeset -A m)
declare -A "$n"
declare -A $n
local -A "${n}_map"
declare -A 'm'
declare -A -- m
declare -gA -- "$n"
readonly -A m
SAMPLE
cat > "$SAMPLES/wide-case.sh" <<'SAMPLE'
a=${v,,pattern}
a=${v^^[a-z]}
a=${1,,}
a=${@^^}
a=${*,}
a=${!ref,,}
a=${a[${b[0]}],,}
a="${a[${b[$i]}]^}"
a=${a[${b[0]}]@U}
SAMPLE
cat > "$SAMPLES/near.sh" <<'SAMPLE'
declare -a list; local -r A=1; declare -g m
my-declare -A m
grep -E declare\ -A\|local f
a=${v:-,}${v%,}${v#^}${v/,/^}${a[1,2]}
readonly -a list; readonly A=1; declare -a -- A; declare -- A=1; readonly "$n"
printf '%s' "declare -A" "$n"
a="${a[${b[0]}]},${a[${b[0]}]:-,}^${a[${b[1,2]}]}"
SAMPLE
# sample_re LABEL ERE FILE WANT: one scan alone hits WANT lines of FILE
sample_re() {
  local got
  got="$(scan_hits "$2" 1 "$SAMPLES/$3" | grep -c . || true)"
  if [ "$got" = "$4" ]; then ok "$1"; else bad "$1 (hit $got lines of $3, want $4)"; fi
}
sample_re "the associative-array scan hits -A among other flags, after a (, with a quoted name, with -- and on readonly" "$ASSOC_RE" wide-assoc.sh 11
sample_re "the case-change scan hits a pattern, \${1,,}, \${@^^}, \${*,}, \${!ref,,} and \${a[\${b[0]}],,}" "$CASE_RE" wide-case.sh 9
sample "the 5f scans pass declare -a, my-declare -A, readonly -a, \${v%,} and \${a[\${b[0]}]}," near.sh 0
# 5g (#5300, #5291). A relative `date -d '5 minutes ago'` is GNU only: BSD date refuses it. A deliberate fallback passes:
#     the GNU form and a BSD one (date -v, or date -r N) joined by `||`, in either order, also over a line ending in `\`
#     or `||`, and with other commands between the two (`date -v ... || gdate -d ... || date -d ...`). Inside touch -t "$(...)" a fallback is a hit too: busybox date (the bash:3.2 image) refuses both forms, so
#     touch gets '' and the file silently keeps today's time. Write touch_ago (scripts/lib/test-portable.sh) or
#     touch -t 202001010000 there. `date -d "@N"` is not relative. Not seen: a relative date held in a variable.
#     A fallback ends at the first `)` after a `||`, so a `$(...)` in a command between the two dates makes it a false hit.
#     A file name that is a date word is a false hit: `date -d "$(cat last)"`.
#     A date -d in one branch of an if/else is a hit even when the other branch uses date -v: join the two with || instead.
SQ="'"
DATE_WORD='(ago|yesterday|tomorrow|last|next|(sec|second|min|minute|hour|day|week|fortnight|month|year)s?)'
DATE_ARG="(\"([^\"]*[^\"A-Za-z_\${])?|$SQ([^$SQ]*[^${SQ}A-Za-z_\${])?|([^][:space:]\"$SQ;|&()]*[^][:space:]\"$SQ;|&()A-Za-z_\${])?)$DATE_WORD([^A-Za-z_]|\$)"
DATE_REL="date([[:space:]][^;|&()]*)?[[:space:]](-[A-Za-z]*d|--date)[=[:space:]]*$DATE_ARG"
DATE_BSD='date([[:space:]][^;|&()]*)?[[:space:]]-[A-Za-z]*[rv]'
DATE_B='(^|[^A-Za-z0-9_-])'
TOUCH_REL="${DATE_B}touch[^;|&()]*[[:space:]]-[A-Za-z]*t[[:space:]]*\"?(\\\$\\(|\`)(([^;()]|\\(([^()]|\\([^()]*\\))*\\))*[^A-Za-z0-9_-])?$DATE_REL"
# date_hits FILE...: the `FILE:LINE:code` statements with a relative date that has no fallback, or one inside touch -t
date_hits() {
  [ "$#" -gt 0 ] || return 0
  mask_files -v quoted=1 -v fill='~' -v join=1 -- "$@" | sed -nE -e "/^MASK-FAILED/{p;d;}" -e "/$TOUCH_REL/{p;d;}" -e h \
    -e "s/$DATE_B$DATE_REL[^;|]*(\|\|[^;|)]*)+$DATE_B$DATE_BSD/ /g" -e "s/$DATE_B$DATE_BSD[^;|]*(\|\|[^;|)]*)+$DATE_B$DATE_REL/ /g" \
    -e "/$DATE_B$DATE_REL/{g;p;}"
}
cat > "$SAMPLES/date-bad.sh" <<'SAMPLE'
a="$(date -d '5 minutes ago' +%s)"
a=$(date -u -d "$n days ago" +%F)
a=$(date +%F --date="-${n} weeks")
a=$(date -d yesterday +%F)
a=$(date -d '1 day ago' +%F || echo none)
a=$(date -d '1 day ago'); b=$(date -v-1d || date -d '1 day ago')
touch -t "$(date -d '5 minutes ago' +%Y%m%d%H%M)" "$f"
a=$(date -v-1d +%F || gdate -d '1 day ago' +%F || true) c=$(date -d '2 days ago' +%F)
SAMPLE
cat > "$SAMPLES/date-touch.sh" <<'SAMPLE'
touch -t "$(date -v-5M +%Y%m%d%H%M 2> /dev/null || date -d '5 minutes ago' +%Y%m%d%H%M)" "$f"
ago() { touch -t "$(date -d "$1 days ago" +%Y%m%d%H%M 2> /dev/null || date -v-"$1"d +%Y%m%d%H%M)" "$2"; }
SAMPLE
cat > "$SAMPLES/date-ok.sh" <<'SAMPLE'
a=$(date -v-"$1"d +%F 2> /dev/null || date -d "$1 days ago" +%F)
a=$(date -u -d '7 days ago' +%F 2> /dev/null || date -u -v-7d +%F 2> /dev/null) || return 0
a=$(date -d '1 hour ago' +%F 2> /dev/null || date -r "$(($(date +%s) - 3600))" +%F)
date -u -d "$d days ago $t" +%F 2> /dev/null \
  || date -u -v-"${d}"d +%F
date -d '1 day ago' +%F 2> /dev/null ||
  date -v-1d +%F
a=$(date -v-1d +%F 2> /dev/null || gdate -d '1 day ago' +%F 2> /dev/null || date -d '1 day ago' +%F)
a=$(date -d '1 day ago' +%F || gdate -d '1 day ago' +%F || date -v-1d +%F)
a=$(date -d "@$epoch" +%F) b=$(date -d "$day" +%F) c=$(date -d "$last_day" +%F)
touch_ago "$f" '5 minutes ago'; touch -t 202001010000 "$f" && a=$(date -d '1 day ago' || date -v-1d)
echo "write date -d '5 minutes ago'"  # date -d '5 minutes ago'
git commit --date='2 days ago' -m x; update -d '2 days ago'
SAMPLE
# sample_date LABEL FILE WANT: date_hits hits WANT statements of FILE
sample_date() {
  local got
  got="$(date_hits "$SAMPLES/$2" | grep -c . || true)"
  if [ "$got" = "$3" ]; then ok "$1"; else bad "$1 (hit $got statements of $2, want $3)"; fi
}
sample_date "the date scan hits every relative date -d with no BSD fallback" date-bad.sh 8
sample_date "the date scan hits touch -t \"\$(date -d ...)\" even with a date -v fallback" date-touch.sh 2
sample_date "the date scan passes a date -d || date -v fallback, date -d @N, touch_ago, quoted text and comments" date-ok.sh 0
# A tracked file that is deleted but not committed is skipped, and the files after it are still read. awk stops at a file it
# can't open, so without this every later file goes unscanned. An awk that fails for another reason is a hit, not a pass.
got="$(scan_hits "$CASE_RE" 1 "$SAMPLES/gone.sh" "$SAMPLES/at.sh" | grep -c 'at\.sh' || true)"
if [ "$got" = 3 ]; then ok "a scan goes on after a file that is gone"; else bad "a scan goes on after a file that is gone (hit $got lines of at.sh, want 3)"; fi
got="$(date_hits "$SAMPLES/gone.sh" "$SAMPLES/date-bad.sh" | grep -c . || true)"
if [ "$got" = 8 ]; then ok "the date scan goes on after a file that is gone"; else bad "the date scan goes on after a file that is gone (hit $got statements, want 8)"; fi
mkdir "$SAMPLES/bin"; printf '#!/bin/bash\nexit 2\n' > "$SAMPLES/bin/awk"; chmod +x "$SAMPLES/bin/awk"
for f in "scan_hits $CASE_RE 1" date_hits; do
  # shellcheck disable=SC2086  # f is a command and its arguments; CASE_RE holds no space
  got="$(PATH="$SAMPLES/bin:$PATH"; hash -r; set -f; $f "$SAMPLES/near.sh")"
  if [ -n "$got" ]; then ok "${f%% *} reports an awk that fails"; else bad "${f%% *} reports an awk that fails (it printed nothing)"; fi
done
command rm -f "$SAMPLES"/*.sh "$SAMPLES/bin/awk"; rmdir "$SAMPLES/bin" "$SAMPLES"
# shellcheck disable=SC2086  # FILES is a space-separated list of tracked paths
hits="$(cd "$ROOT" && date_hits $FILES)"
DATE_LABEL="BSD date has no -d 'N minutes ago' (add a || date -v fallback; in touch -t use touch_ago or a fixed date)"
if [ -n "$hits" ]; then bad "$DATE_LABEL"; printf '%s\n' "$hits" | sed 's/^/      | /'; else ok "$DATE_LABEL"; fi
scan "bash 3.2 has no associative arrays (declare -A / local -A)" "$ASSOC_RE" 1
scan "bash 3.2 has no \${var,,}, \${var^^} or \${var@U} (shopt -s nocasematch, or tr)" "$CASE_RE" 1
# 5d. macOS /tmp is a symlink to /private/tmp, and the stub claude runs under env -i, so its $PWD is the physical path:
#     skill-evals' /tmp roots must be taken through pwd -P ("claude cwd"). 4b moves only TMPDIR, which they ignore.
hits="$(cd "$ROOT" && grep -nE 'mktemp -d /tmp/' scripts/tests/skill-evals.test.sh | grep -v 'pwd -P')"
if [ -n "$hits" ]; then bad "skill-evals.test.sh takes its /tmp roots through pwd -P (macOS /tmp -> /private/tmp)"; printf '%s\n' "$hits" | sed 's/^/      | scripts\/tests\/skill-evals.test.sh:/'
else ok "skill-evals.test.sh takes its /tmp roots through pwd -P (macOS /tmp -> /private/tmp)"; fi
# 5e. the padding is behavioural too: 4b runs skill-evals with a wc that pads like BSD's.
WCSHIM="$(mktemp -d)"
cat > "$WCSHIM/wc" <<SH
#!/bin/bash
out="\$("$(command -v wc)" "\$@")" || exit \$?
printf '%s\n' "\$out" | "$real_sed" -E 's/^ *([0-9]+)/       \1/'
SH
chmod +x "$WCSHIM/wc"

# 4b. /var -> /private/var: mktemp -d under a symlinked TMPDIR, as macOS's /var/folders is (skill-evals: "AW_DIR differs"),
#     with a wc that pads its count as BSD's does (5e).
LINKTMP="$(mktemp -u "${TMPDIR:-/tmp}/parity-linktmp.XXXXXX")"; REALTMP="$(mktemp -d)"; ln -s "$REALTMP" "$LINKTMP"
if native_linked_tmp_bsd_wc; then
  native_skip "skill-evals.test.sh with TMPDIR behind a symlink and BSD wc's padded counts"
elif out="$(cd "$ROOT" && env -u AW_META_LANE -u AW_META_TEAM -u TMUX TMPDIR="$LINKTMP" PATH="$WCSHIM:$PATH" bash scripts/tests/skill-evals.test.sh 2>&1)"; then
  ok "skill-evals.test.sh passes with TMPDIR behind a symlink (macOS /var -> /private/var) and BSD wc's padded counts"
else
  bad "skill-evals.test.sh fails with TMPDIR behind a symlink (macOS /var -> /private/var) and BSD wc's padded counts"
  printf '%s\n' "$out" | grep -E 'FAIL' | head -5 | sed 's/^/      | /'
fi
command rm -f "$LINKTMP" "$WCSHIM/wc"; rmdir "$REALTMP" "$WCSHIM" 2> /dev/null
# 4c. heavy-cap-reserve on a PATH without timeout: test-portable.sh's fallback timeout must not leave its sleep holding
#     the caller's stdout ("reserve 1, both slots busy, timeout 2 gives up inside 6 s": got "none slow 10s").
if native_no_setsid_timeout; then
  native_skip "heavy-cap-reserve.test.sh without setsid and timeout on PATH"
elif out="$(cd "$ROOT" && env -u AW_META_LANE -u AW_META_TEAM -u TMUX PATH="$NOTOOLS" bash scripts/tests/heavy-cap-reserve.test.sh 2>&1)"; then
  ok "heavy-cap-reserve.test.sh passes without setsid and timeout on PATH"
else
  bad "heavy-cap-reserve.test.sh fails without setsid and timeout on PATH"
  printf '%s\n' "$out" | grep -E 'not ok|FAIL' | head -5 | sed 's/^/      | /'
fi
# 4d. no /proc/meminfo (macOS): heavy.sh's memory guard must read vm_stat instead, or slot 2 and the meta reserve are gone
#     (the wrapper rows got 0 for 124 and 124 for 0). A fake vm_stat reports 32 GB free; bwrap hides /proc/meminfo.
if command -v bwrap > /dev/null 2>&1 && bwrap --dev-bind / / true 2> /dev/null; then
  cat > "$SHIM/vm_stat" <<'SH'
#!/bin/bash
cat <<'OUT'
Mach Virtual Memory Statistics: (page size of 16384 bytes)
Pages free:                              1048576.
Pages active:                             200000.
Pages inactive:                           524288.
Pages speculative:                        524288.
Pages throttled:                               0.
Pages wired down:                         100000.
OUT
SH
  chmod +x "$SHIM/vm_stat"
  if out="$(cd "$ROOT" && env -u AW_META_LANE -u AW_META_TEAM -u TMUX PATH="$SHIM:$PATH" \
      bwrap --dev-bind / / --ro-bind /dev/null /proc/meminfo bash scripts/tests/heavy-cap-reserve.test.sh 2>&1)"; then
    ok "heavy-cap-reserve.test.sh passes without /proc/meminfo (vm_stat on PATH)"
  else
    bad "heavy-cap-reserve.test.sh fails without /proc/meminfo (vm_stat on PATH)"
    printf '%s\n' "$out" | grep -E 'not ok|FAIL' | head -5 | sed 's/^/      | /'
  fi
  command rm -f "$SHIM/vm_stat"
else
  echo "SKIP: heavy-cap-reserve without /proc/meminfo (no working bwrap)"
fi

# Part 7: under pipefail, a reader that leaves at the first hit (grep -q, grep -m, and on GNU grep also grep >/dev/null)
# kills the command before it with SIGPIPE, and the pipe then reports the hit as a miss. The bash builtin printf writes a
# line at a time, so a few short lines are enough. Write `grep -q PAT <<< "$var"` or `<<< "$(command)"`.
PIPE_EARLY='(^|[^|])\|&?[[:space:]]*(([A-Za-z_]+=[^[:space:]]*|command)[[:space:]]+)*[ef]?grep(([[:space:]]+-[^[:space:]]+)*[[:space:]]+(-[A-Za-z0-9]*[qm][A-Za-z0-9]*|--quiet|--silent|--max-count)|[^|;&)]*[^2|;&)]>[[:space:]]*/dev/null)'
# pipe_hits FILE...: the `FILE:LINE:code` lines of PIPE_EARLY
pipe_hits() { mask_files -v quoted=1 -v join=1 -- "$@" | grep -E -- "^MASK-FAILED|$PIPE_EARLY" || true; }
# The files where pipefail is on: the ones that set it, and the ones a script that sets it reads with `source`.
pipefail_files() {
  git ls-files -- setup.sh scripts providers skills config/hooks | grep -E '\.sh$' | grep -vE '/tests/|\.test\.sh$' |
    while IFS= read -r f; do
      case "$f" in
        providers/* | scripts/lib/* | scripts/*-lib.sh | scripts/mac/common.sh | scripts/mac/lib.sh) echo "$f" ;;
        *) if [ -f "$f" ] && grep -qE '^[[:space:]]*set[[:space:]].*pipefail' "$f"; then echo "$f"; fi ;;
      esac
    done
}
# These cannot lie, as `FILE|part of the line`.
PIPE_OK='setup.sh|id -nG
setup.sh|-print -quit
setup.sh|echo "$PATH"
scripts/lib/with-tty.sh|script --version
scripts/skills-toolkit-rewrite.sh|cksum
scripts/mac/common.sh|workload list
scripts/mac/lib.sh|$renames
scripts/check-skill-requires.sh|awk
config/hooks/meta-outbox.sh|grep -m1'
# setup.sh: id writes to tr, which writes once; find -print -quit and script --version write one line; tr writes PATH once.
# cksum writes one line. awk writes a Result block (under 4 KB) once. meta-outbox.sh keeps the value and not the status.
# scripts/mac/ runs only on macOS, whose grep reads all of its input when it writes to /dev/null.
TMPF="$SHIM/pipe.sh"
printf '%s\n' 'a | grep -q x' 'a |' '  LC_ALL=C grep -Eiq x' 'a | grep -m1 x' 'a | grep x >/dev/null' > "$TMPF"
good="$SHIM/pipe-good.sh"
printf '%s\n' 'grep -q x <<< "$(a)"' 'a || grep -q x f' 'a | grep x 2>/dev/null' 'echo "a | grep -q x"' 'a | grep -c x' > "$good"
if [ "$(pipe_hits "$TMPF" | wc -l | tr -d ' ')" = 4 ] && [ -z "$(pipe_hits "$good")" ]; then
  ok "the rule for pipes into grep tells a bad one from a good one"
else
  bad "the rule for pipes into grep tells a bad one from a good one"
fi
rm -f "$TMPF" "$good"
# pipe_new FILE...: the hits that PIPE_OK does not list. A function: bash 3.2 cannot read `case` inside $( ).
pipe_new() {
  local hit file part at allowed
  pipe_hits "$@" | while IFS= read -r hit; do
    allowed=0
    at="${hit#*:}"; at="${at%%:*}"
    while IFS='|' read -r file part; do
      case "$hit" in "$file":*) case "$(sed -n "${at},$((at + 2))p" "$file")" in *"$part"*) allowed=1 ;; esac ;; esac
    done <<< "$PIPE_OK"
    [ "$allowed" = 1 ] || printf '%s\n' "$hit"
  done
}
# shellcheck disable=SC2046  # tracked paths without spaces
hits="$(cd "$ROOT" && pipe_new $(pipefail_files))"
label="no pipe under pipefail into a grep that leaves at the first hit (a hit read as a miss)"
if [ -n "$hits" ]; then bad "$label"; printf '%s\n' "$hits" | sed 's/^/      | /'; else ok "$label"; fi

# Part 6 (#5193): hook-costs on bash 3.2 itself. macOS /bin/bash is 3.2.57: no EPOCHREALTIME, no printf %(%s)T, a process
#     substitution that starts with INT ignored, and `exec` of a missing script that exits 126. The bash:3.2 Docker image
#     (musl, busybox tools) is the same shell on Linux. Skipped without docker, without the image or when apk can't fetch jq
#     and perl; on macOS the pool already runs the suite on the real 3.2.
if darwin; then
  native_skip "config/hooks/tests/hook-costs.test.sh on bash 3.2"
elif command -v docker > /dev/null 2>&1 && docker image inspect bash:3.2 > /dev/null 2>&1; then
  if out="$(docker run --rm -v "$ROOT:/w:ro" bash:3.2 sh -c 'apk add --no-cache jq perl > /dev/null 2>&1 || { echo NOAPK; exit 3; }; cd /w && bash config/hooks/tests/hook-costs.test.sh' 2>&1)"; then
    ok "config/hooks/tests/hook-costs.test.sh passes on bash 3.2"
  elif grep -q '^NOAPK$' <<< "$out"; then
    echo "SKIP: hook-costs on bash 3.2 (apk could not fetch jq and perl)"
  else
    bad "config/hooks/tests/hook-costs.test.sh fails on bash 3.2"
    printf '%s\n' "$out" | grep -E '^not ok|passed' | head -12 | sed 's/^/      | /'
  fi
else
  echo "SKIP: hook-costs on bash 3.2 (no docker or no bash:3.2 image)"
fi

[ "$FAILS" -eq 0 ] || { echo "ci-runner-parity: $FAILS check(s) failed"; exit 1; }
echo "ci-runner-parity: all checks passed"
