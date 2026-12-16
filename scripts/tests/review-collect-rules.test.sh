#!/usr/bin/env bash
# Tests for skills/review/scripts/collect-rules.sh on a repo whose root AGENTS.md is over the bundle cap (#4992):
# the root file still reaches the bundle as its headed sections, the cut sections are listed by heading, a glob-matched
# rule ranks above an always-apply rule, and every rule is still read from the base commit.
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
if sed -n '/^## Not included/,$p' "$B" | grep -q 'AGENTS\.md.*## Commands'; then ok; else bad "the cut section is not listed by heading under Not included"; fi
if sed -n '/^## Not included/,$p' "$B" | grep -q 'Not a heading'; then bad "a comment inside a code fence was read as a heading"; else ok; fi
if sed -n '/^## Not included/,$p' "$B" | grep -q 'Merge Gate'; then bad "an included section is listed as cut"; else ok; fi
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

echo "review-collect-rules: $passes passed, $fails failed"
[ "$fails" -eq 0 ]
