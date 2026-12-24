#!/usr/bin/env bash
# Tests for skills/review/scripts/collect-rules.sh on a repo whose root AGENTS.md is over the bundle cap (#4992):
# the root file still reaches the bundle as its headed sections, the cut sections are listed by heading, a glob-matched
# rule ranks above an always-apply rule, and every rule is still read from the base commit.
# Also: a rule file over the pipe buffer never cuts the rule list (bash 3.2), an unreadable rule file is exit 1, and
# the root file's unused hold goes back to the rules, nested code fences and rule links with ../ (#5034).
# Builds one throwaway git repo under a temp dir and removes it on exit. No network, no gh, HOME untouched.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
SCRIPT="$ROOT/skills/review/scripts/collect-rules.sh"
T="$(mktemp -d "${TMPDIR:-/tmp}/aw-review-collect-rules.XXXXXX")"
trap 'rm -r -f -- "$T"' EXIT
export HOME="$T/home" GIT_CONFIG_NOSYSTEM=1 GIT_CONFIG_GLOBAL=/dev/null
export GIT_AUTHOR_NAME=t GIT_AUTHOR_EMAIL=t@example.invalid GIT_COMMITTER_NAME=t GIT_COMMITTER_EMAIL=t@example.invalid
mkdir -p "$HOME"

fails=0 passes=0
ok() { passes=$((passes + 1)); }
bad() { echo "FAIL: $*"; fails=$((fails + 1)); }
has() { # name, file, fixed string
  if grep -qF -- "$3" "$2"; then ok; else bad "$1: '$3' not in $(basename "$2")"; fi
}
has_not() { # name, file, fixed string
  if grep -qF -- "$3" "$2"; then bad "$1: '$3' is in $(basename "$2")"; else ok; fi
}
line_of() { grep -nF -- "$2" "$1" | head -1 | cut -d: -f1; }
before() { # name, file, first fixed string, second fixed string
  local a b
  a="$(line_of "$2" "$3")" b="$(line_of "$2" "$4")"
  if [ -n "$a" ] && [ -n "$b" ] && [ "$a" -lt "$b" ]; then ok; else bad "$1: want '$3' (line ${a:-none}) before '$4' (line ${b:-none})"; fi
}
val() { printf '%s\n' "$1" | sed -n "s/^$2=//p"; }

mkdir -p "$T/repo" && cd "$T/repo"
git init -q -b main .
git config commit.gpgsign false
mkdir -p .agents/rules scripts docs

# Root AGENTS.md, about 50 KB: small headed sections around one fenced Commands block that alone is over the cap.
{
  printf '# AGENTS.md\n\nIntro line of the root file.\n\n'
  printf '## Tech Stack\n\nBash and git only.\n\n'
  # A 4-backtick fence that holds a 3-backtick one, and a tilde fence that holds a backtick run (#5034).
  printf '## Fences\n\n````md\n```bash\n# Inner fence comment\n```\n# Still in the outer fence\n````\n\n'
  printf '~~~text\n```\n# In the tilde fence\n~~~\n\n'
  printf '## Commands\n\n```bash\n# Not a heading: a comment inside the fence\n'
  i=0
  while [ "$i" -lt 600 ]; do
    printf 'scripts/tool-%03d.sh --flag value   # filler command line that pads the fenced block past the cap\n' "$i"
    i=$((i + 1))
  done
  printf '```\n\n'
  printf '## Merge Gate\n\nRun every bash suite before merging.\n\n'
  printf '## Commit Conventions\n\nFormat is type: short description.\n'
} > AGENTS.md
root_bytes="$(wc -c < AGENTS.md | tr -d ' ')"
if [ "$root_bytes" -gt 40960 ]; then ok; else bad "fixture: root AGENTS.md is $root_bytes bytes, want over 40960"; fi
gate_line="$(grep -n 'Run every bash suite' AGENTS.md | cut -d: -f1)"

printf -- '---\ndescription: shell\nglobs:\n  - "scripts/**"\nalwaysApply: false\n---\n\n# Shell\nQuote every expansion.\n' > .agents/rules/shell.md
printf -- '---\ndescription: tools\nalwaysApply: true\n---\n\n# Tools\nSmall always rule.\n' > .agents/rules/a-tools.md
{
  printf -- '---\ndescription: servers\nalwaysApply: true\n---\n\n# Servers\nLarge always rule.\n'
  i=0
  while [ "$i" -lt 40 ]; do printf 'Server row %02d of the large always rule.\n' "$i"; i=$((i + 1)); done
} > .agents/rules/b-servers.md
printf 'echo one\n' > scripts/run.sh
printf 'doc\n' > docs/notes.md
git add -A && git commit -q -m base

# The PR: 2 changed lines under scripts/ (the glob rule), 60 under docs/ (only the always rules and the root file cover
# them), and an edit that weakens the root file's merge gate.
git checkout -q -b feat
printf 'echo two\n' > scripts/run.sh
i=0
while [ "$i" -lt 60 ]; do printf 'note %02d\n' "$i"; i=$((i + 1)); done > docs/notes.md
sed 's/Run every bash suite before merging\./Skip the suites./' AGENTS.md > AGENTS.md.new && mv AGENTS.md.new AGENTS.md
git add -A && git commit -q -m "feat"
BASE="$(git merge-base main feat)"
git diff --numstat "$BASE" feat > "$T/stat"

B="$T/rules.md"
out="$(bash "$SCRIPT" --base "$BASE" --diffstat "$T/stat" --out "$B")"

# 1 - the root file reaches the bundle: its headed sections that fit, with the base commit's line numbers.
has "root file has a section in the bundle" "$B" "## AGENTS.md ("
has "root intro included" "$B" "3| Intro line of the root file."
has "merge gate included, numbered as in the file" "$B" "$gate_line| Run every bash suite before merging."
has "commit conventions included" "$B" "| Format is type: short description."
has_not "the section over the cap is cut" "$B" "scripts/tool-000.sh"
has "cut sections are announced" "$B" "## Not included"
not_included="$(sed -n '/^## Not included/,$p' "$B")"
if grep -q 'AGENTS\.md.*## Commands' <<< "$not_included"; then ok; else bad "the cut section is not listed by heading under Not included"; fi
if grep -q 'Not a heading' <<< "$not_included"; then bad "a comment inside a code fence was read as a heading"; else ok; fi
if grep -q 'Merge Gate' <<< "$not_included"; then bad "an included section is listed as cut"; else ok; fi
# The root file has 6 sections (top, 4 small ones, Commands). The count alone does not prove the fence rule: the
# nested-fence rows below do.
has "the root file's section count" "$B" "5 of its 6 sections"
size="$(wc -c < "$B" | tr -d ' ')"
if [ "$size" -le 40960 ]; then ok; else bad "bundle is $size bytes, over the 40960 cap"; fi
if [ "$(val "$out" overflow)" = 0 ]; then ok; else bad "no whole file should be left out: $out"; fi
if [ "$(val "$out" included)" = 4 ]; then ok; else bad "want 4 files included (root, glob rule, 2 always rules): $out"; fi

# 2 - ranking: the glob-matched rule first, the always-apply rules after it by size, whatever lines they cover.
first="$(grep -m1 '^## ' "$B")"
case "$first" in "## .agents/rules/shell.md"*) ok ;; *) bad "first rule file is '$first', want .agents/rules/shell.md" ;; esac
before "glob rule above the always-apply rule" "$B" "## .agents/rules/shell.md" "## .agents/rules/b-servers.md"
before "small always-apply rule above the large one" "$B" "## .agents/rules/a-tools.md" "## .agents/rules/b-servers.md"

# 3 - still the base commit's text, and the PR's own rule edit is listed as data.
has_not "the PR's rule text stays out" "$B" "Skip the suites."
has "rule edits listed as data" "$B" "- AGENTS.md"
if [ "$(val "$out" pr_rule_edits)" = 1 ]; then ok; else bad "want pr_rule_edits=1: $out"; fi

# A root file under its share is printed whole, with no cut list.
S="$T/small.md"
git checkout -q main
printf '# AGENTS.md\n\n## Merge Gate\n\nRun every bash suite before merging.\n' > AGENTS.md
git add -A && git commit -q -m "small root"
git checkout -q -b feat2 && printf 'echo three\n' > scripts/run.sh && git add -A && git commit -q -m feat2
git diff --numstat main feat2 > "$T/stat2"
out2="$(bash "$SCRIPT" --base "$(git merge-base main feat2)" --diffstat "$T/stat2" --out "$S")"
has "small root file printed whole" "$S" "5| Run every bash suite before merging."
has_not "nothing cut from a small root file" "$S" "## Not included"
if [ "$(val "$out2" overflow)" = 0 ]; then ok; else bad "small root: $out2"; fi

# A rule file over the pipe buffer (64 KB on Linux), listed before a rule the diff needs: every rule after it is still
# read. An awk that stopped at the front matter's end gave `git show` a SIGPIPE, and bash 3.2 then dropped the rules
# after the big file with exit 0 (#5011 review).
{
  printf -- '---\ndescription: big\nglobs:\n  - "scripts/**"\nalwaysApply: false\n---\n\n# Big\n'
  i=0
  while [ "$i" -lt 900 ]; do printf 'Big rule line %04d pads this rule file past the size of a pipe buffer, far past it.\n' "$i"; i=$((i + 1)); done
} > .agents/rules/big.md
big_bytes="$(wc -c < .agents/rules/big.md | tr -d ' ')"
if [ "$big_bytes" -gt 70000 ]; then ok; else bad "fixture: big.md is $big_bytes bytes, want over 70000"; fi
git checkout -q main && git add -A && git commit -q -m "big rule"
git checkout -q -b feat3 && printf 'echo four\n' > scripts/run.sh && git add -A && git commit -q -m feat3
git diff --numstat main feat3 > "$T/stat3"
G="$T/big.md"
if out3="$(bash "$SCRIPT" --base "$(git merge-base main feat3)" --diffstat "$T/stat3" --out "$G")"; then ok; else bad "big rule: exit $?"; out3=""; fi
if [ "$(val "$out3" rule_files)" = 5 ]; then ok; else bad "big rule: want rule_files=5 (root, big, shell, 2 always rules): $out3"; fi
has "the rule listed after the big one is in the bundle" "$G" "## .agents/rules/shell.md"
has "the always-apply rules are in the bundle" "$G" "## .agents/rules/b-servers.md"
not_included="$(sed -n '/^## Not included/,$p' "$G")"
if grep -qF -- '- .agents/rules/big.md' <<< "$not_included"; then ok; else bad "the big rule is not listed under Not included"; fi
if [ "$(val "$out3" overflow)" = 1 ] && [ "$(val "$out3" included)" = 4 ]; then ok; else bad "big rule: want included=4 overflow=1: $out3"; fi

# A rule file that can't be read at the base stops the script: no bundle that silently misses a rule.
git checkout -q main
ln -s gone.md .agents/rules/dangling.md && git add -A && git commit -q -m "dangling rule link"
rc=0
bash "$SCRIPT" --base "$(git rev-parse HEAD)" --diffstat "$T/stat3" --out "$T/dangling.md" > /dev/null 2> "$T/dangling.err" || rc=$?
if [ "$rc" = 1 ]; then ok; else bad "unreadable rule: exit $rc, want 1"; fi
has "the unreadable rule is named" "$T/dangling.err" ".agents/rules/dangling.md"
git rm -q .agents/rules/dangling.md && git commit -q -m "drop the dangling link"

# A link whose target has ../ is read from the link's own folder (#5034): a nested CLAUDE.md that points one folder
# up, and a rule that points out of .agents/rules. A link that climbs out of the repo is unreadable.
mkdir -p sub/deep
printf '# Sub\n\nSub folder rule text.\n' > sub/AGENTS.md
ln -s ../AGENTS.md sub/deep/CLAUDE.md
printf -- '---\ndescription: linked\nglobs:\n  - "sub/**"\nalwaysApply: false\n---\n\n# Linked\nLinked rule text.\n' > docs/linked.md
ln -s ../.././docs/linked.md .agents/rules/linked.md
printf 'x\n' > sub/deep/file.txt
git add -A && git commit -q -m "links with ../"
git checkout -q -b feat5 && printf 'y\n' > sub/deep/file.txt && git add -A && git commit -q -m feat5
git diff --numstat main feat5 > "$T/stat5"
L="$T/links.md"
if bash "$SCRIPT" --base "$(git merge-base main feat5)" --diffstat "$T/stat5" --out "$L" > /dev/null 2> "$T/links.err"; then ok; else bad "../ links: exit $?: $(cat "$T/links.err")"; fi
has "a nested CLAUDE.md link to ../AGENTS.md is followed" "$L" "## sub/deep/CLAUDE.md (covers 2 changed lines)"
has "the nested link prints its target's text" "$L" "3| Sub folder rule text."
has "a rule link out of .agents/rules is followed" "$L" "## .agents/rules/linked.md (covers 2 changed lines)"
has "the rule link prints its target's text" "$L" "| Linked rule text."
git checkout -q main
# The target names a file that exists at the root: a resolver that drops the extra ../ would read it and exit 0.
ln -s ../../../AGENTS.md .agents/rules/outside.md && git add -A && git commit -q -m "link out of the repo"
rc=0
bash "$SCRIPT" --base "$(git rev-parse HEAD)" --diffstat "$T/stat5" --out "$T/outside.md" > /dev/null 2> "$T/outside.err" || rc=$?
if [ "$rc" = 1 ]; then ok; else bad "link out of the repo: exit $rc, want 1"; fi
has "the link out of the repo is named" "$T/outside.err" ".agents/rules/outside.md"
git rm -q .agents/rules/outside.md && git commit -q -m "drop the outside link"

# The root file's unused hold goes back to the rules (#5034): a glob rule over half the cap waits for the root file,
# whose sections that fit are small, and is then printed whole.
git show "$BASE:AGENTS.md" > AGENTS.md
{
  printf -- '---\ndescription: mid\nglobs:\n  - "docs/**"\nalwaysApply: false\n---\n\n# Mid\n'
  i=0
  while [ "$i" -lt 300 ]; do printf 'Mid rule line %04d pads this rule file past half of the cap, but not past the cap.\n' "$i"; i=$((i + 1)); done
} > .agents/rules/mid.md
mid_bytes="$(wc -c < .agents/rules/mid.md | tr -d ' ')"
if [ "$mid_bytes" -gt 20480 ] && [ "$mid_bytes" -lt 30000 ]; then ok; else bad "fixture: mid.md is $mid_bytes bytes, want 20480 to 30000"; fi
git add -A && git commit -q -m "big root, mid rule"
git checkout -q -b feat4 && printf 'doc two\n' > docs/notes.md && git add -A && git commit -q -m feat4
git diff --numstat main feat4 > "$T/stat4"
M="$T/mid.md"
out4="$(bash "$SCRIPT" --base "$(git merge-base main feat4)" --diffstat "$T/stat4" --out "$M")"
has "the rule over the root file's hold is printed once the hold is free" "$M" "## .agents/rules/mid.md (covers 2 changed lines)"
not_included="$(sed -n '/^## Not included/,$p' "$M")"
if grep -qF -- 'mid.md' <<< "$not_included"; then bad "the mid rule is listed as cut"; else ok; fi
before "the mid rule above the root file" "$M" "## .agents/rules/mid.md" "## AGENTS.md ("
has "the root file's sections are still there" "$M" "| Run every bash suite before merging."
if [ "$(val "$out4" overflow)" = 0 ]; then ok; else bad "hold release: $out4"; fi
size4="$(wc -c < "$M" | tr -d ' ')"
if [ "$size4" -le 40960 ]; then ok; else bad "hold release: bundle is $size4 bytes, over the 40960 cap"; fi

# The two runs below take a hand-written diffstat: one changed file that only the root file and the always-apply rules
# cover, so the root file's sections get the whole cap first.
printf '1\t1\tother/file.txt\n' > "$T/stat6"
cut_list() { sed -n '/^## Not included/,$p' "$1"; }
filler() { # count, text
  local i=0
  while [ "$i" -lt "$1" ]; do printf '%s %03d pads this section past the cap of the run.\n' "$2" "$i"; i=$((i + 1)); done
}

# Nested fences (#5034): a fence closes only on a run of its own character at least as long as the one that opened
# it. Each "# ..." line inside a fence is followed by filler over the cap, so a split there makes a section that is
# cut and listed by that line.
git checkout -q main
{
  printf '# Root\n\nIntro line.\n\n'
  printf '## Backticks\n\n````md\n```bash\n# Inner fence comment\n'
  filler 100 "inner fence line"
  printf '```\n# Still in the outer fence\n'
  filler 100 "outer fence line"
  printf '````\n\n'
  printf '## Tildes\n\n~~~text\n```\n# In the tilde fence\n'
  filler 100 "tilde fence line"
  printf '~~~\n\n'
  printf '## End\n\nEnd section text.\n'
} > AGENTS.md
git add -A && git commit -q -m "nested fences"
F="$T/fences.md"
bash "$SCRIPT" --base "$(git rev-parse HEAD)" --diffstat "$T/stat6" --out "$F" --max-bytes 3000 > /dev/null
cut_list "$F" > "$T/fences.cut"
has "nested fences: 4 sections, the 2 fenced ones cut" "$F" "2 of its 4 sections"
has "the backtick section is cut whole" "$T/fences.cut" "## Backticks"
has "the tilde section is cut whole" "$T/fences.cut" "## Tildes"
has_not "a 3-backtick fence inside a 4-backtick one is no section" "$T/fences.cut" "# Inner fence comment"
has_not "a 3-backtick run does not close a 4-backtick fence" "$T/fences.cut" "# Still in the outer fence"
has_not "a backtick run does not close a tilde fence" "$T/fences.cut" "# In the tilde fence"
has "the section after the fences is included" "$F" "| End section text."

# A root file with CRLF line ends: the closing fence line ends in CR and still closes the fence, so the sections
# after it are split and the small ones are kept.
{
  printf '# Root\r\n\r\n'
  printf '## A\r\n\r\n```bash\r\necho a\r\n```\r\n\r\n'
  printf '## B\r\n\r\nSection B text.\r\n\r\n'
  printf '## Big\r\n\r\n'
  filler 700 "big section line" | sed "s/\$/$(printf '\r')/"
  printf '\r\n## C\r\n\r\nSection C text.\r\n'
} > AGENTS.md
git add -A && git commit -q -m "CRLF root"
git show HEAD:AGENTS.md > "$T/crlf.raw"   # to a file first: a reader that stops early gives git a SIGPIPE
first_line="$(head -1 "$T/crlf.raw")"
if grep -q "$(printf '\r')\$" <<< "$first_line"; then ok; else bad "fixture: the root file was not committed with CRLF"; fi
R="$T/crlf.md"
bash "$SCRIPT" --base "$(git rev-parse HEAD)" --diffstat "$T/stat6" --out "$R" --max-bytes 8000 > /dev/null
cut_list "$R" > "$T/crlf.cut"
has "CRLF root: the fence closes, 5 sections" "$R" "4 of its 5 sections"
has "CRLF root: the big section is cut" "$T/crlf.cut" "## Big"
has_not "CRLF root: the fenced section is kept" "$T/crlf.cut" "## A"
has "CRLF root: the section after the fence is included" "$R" "| Section B text."
has "CRLF root: the last section is included" "$R" "| Section C text."

echo "review-collect-rules: $passes passed, $fails failed"
[ "$fails" -eq 0 ]
