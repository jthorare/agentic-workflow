#!/usr/bin/env bash
# scripts/check-skills-worktree-path.sh: the real tree passes; a planted skill with a bare `git worktree add` fails naming
# file:line; using worktree-path.sh in the same file fixes it; prose mentions pass; bad usage exits 2.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CHECK="$ROOT/scripts/check-skills-worktree-path.sh"
TMP="$(mktemp -d)"
trap 'rm -r "$TMP"' EXIT

fails=0
ok() { echo "PASS: $1"; }
bad() { echo "FAIL: $1"; fails=$((fails + 1)); }

out="$(bash "$CHECK" 2>&1)"; rc=$?
[ "$rc" = 0 ] && ok "the real tree passes" || bad "real tree rc=$rc: $out"

SK="$TMP/skills/planted"
mkdir -p "$SK" "$TMP/bootstrap"
printf '# planted\n\n```bash\ngit worktree add -b x "$HOME/wt/x" main\n```\n' > "$SK/SKILL.md"
out="$(bash "$CHECK" "$TMP" 2>&1)"; rc=$?
{ [ "$rc" = 1 ] && grep -q "planted/SKILL.md:4" <<<"$out"; } && ok "a fenced bare git worktree add fails naming file:line" || bad "fenced rc=$rc out=$out"

printf '# planted\n\nRun `git -C "$MAIN" worktree add -b x "$WT" main`.\n' > "$SK/SKILL.md"
out="$(bash "$CHECK" "$TMP" 2>&1)"; rc=$?
{ [ "$rc" = 1 ] && grep -q "planted/SKILL.md:3" <<<"$out"; } && ok "an inline git -C worktree add fails" || bad "inline rc=$rc out=$out"

printf '#!/usr/bin/env bash\n# git worktree add is described here\ngit -C "$repo" worktree add -q "$path" main\n' > "$SK/make.sh"
printf '# planted\n' > "$SK/SKILL.md"
out="$(bash "$CHECK" "$TMP" 2>&1)"; rc=$?
{ [ "$rc" = 1 ] && grep -q "make.sh:3" <<<"$out" && ! grep -q "make.sh:2" <<<"$out"; } && ok "a .sh command fails, its comment does not" || bad "sh rc=$rc out=$out"

printf '#!/usr/bin/env bash\npath="$(bash "$HERE/../../_shared/worktree-path.sh" x)"\ngit -C "$repo" worktree add -q "$path" main\n' > "$SK/make.sh"
bash "$CHECK" "$TMP" >/dev/null 2>&1 && ok "naming worktree-path.sh in the file makes it pass" || bad "helper did not fix the .sh"

: > "$SK/make.sh"
printf '# planted\n\n```bash\nWT=$(worktree-path.sh x)\ngit worktree add -b x "$WT" main\n```\n' > "$SK/SKILL.md"
bash "$CHECK" "$TMP" >/dev/null 2>&1 && ok "using the helper in a SKILL.md passes" || bad "helper did not fix the md"

printf '# planted\n\nNo `git worktree add`: use `git checkout -b`. Teardown runs `git worktree remove --force`.\n' > "$SK/SKILL.md"
out="$(bash "$CHECK" "$TMP" 2>&1)"; rc=$?
[ "$rc" = 0 ] && ok "prose that says no \`git worktree add\` passes" || bad "prose rc=$rc out=$out"

printf '# b\n\n```\ngit worktree add x y\n```\n' > "$TMP/bootstrap/SKILL.md"
out="$(bash "$CHECK" "$TMP" 2>&1)"; rc=$?
{ [ "$rc" = 1 ] && grep -q "bootstrap/SKILL.md:4" <<<"$out"; } && ok "bootstrap/ is scanned" || bad "bootstrap rc=$rc out=$out"

# remove (#5770): with status.showUntrackedFiles=no a plain remove deletes untracked files.
mkdir -p "$TMP/scripts/tests"
printf '# planted\n' > "$SK/SKILL.md"
printf '# b\n' > "$TMP/bootstrap/SKILL.md"
for where in skills/planted/SKILL.md skills/planted/make.sh bootstrap/SKILL.md scripts/tool.sh; do
  for cmd in 'git worktree remove ../wt' 'git -C "$(main dir)" worktree remove "$wt"' 'git -c core.x=1 worktree remove ../wt'; do
    printf 'x\nRun `%s`, then `rm --force y`.\n' "$cmd" > "$TMP/$where"
    out="$(bash "$CHECK" "$TMP" 2>&1)"; rc=$?
    { [ "$rc" = 1 ] && grep -q "$where:2" <<<"$out"; } && ok "$where fails on: $cmd" || bad "$where $cmd rc=$rc out=$out"
  done
  : > "$TMP/$where"
done

for cmd in 'git -c status.showUntrackedFiles=all worktree remove ../wt' 'git -C "$m" -c status.showUntrackedFiles=all worktree remove ../wt' \
  'git worktree remove --force ../wt' 'git -C "$m" worktree remove -f "$wt"' 'sindri worktree remove wt_1'; do
  printf 'Run `%s`.\n' "$cmd" > "$SK/SKILL.md"
  out="$(bash "$CHECK" "$TMP" 2>&1)"; rc=$?
  [ "$rc" = 0 ] && ok "passes: $cmd" || bad "$cmd rc=$rc out=$out"
done

printf 'a: `git -c status.showUntrackedFiles=all worktree remove x` or `git worktree remove y`\n' > "$SK/SKILL.md"
bash "$CHECK" "$TMP" >/dev/null 2>&1; [ $? = 1 ] && ok "a plain remove next to a safe one fails" || bad "second remove on a line missed"
: > "$SK/SKILL.md"

printf 'git worktree remove x\n' > "$TMP/scripts/tests/fixture.test.sh"
bash "$CHECK" "$TMP" >/dev/null 2>&1; [ $? = 0 ] && ok "scripts/tests/ fixtures are not scanned" || bad "scripts/tests was scanned"

bash "$CHECK" "$TMP/missing" >/dev/null 2>&1; rc=$?
[ "$rc" = 2 ] && ok "a missing dir exits 2" || bad "missing dir rc=$rc"
bash "$CHECK" a b >/dev/null 2>&1; rc=$?
[ "$rc" = 2 ] && ok "two arguments exit 2" || bad "two args rc=$rc"

# Processes, not seconds: a shim on PATH logs every external command the check starts.
SHIM="$TMP/shim"; mkdir -p "$SHIM"
for t in awk basename cut dirname find grep perl sed sort tr wc xargs; do
  printf '#!/bin/sh\necho %s >>"%s"\nexec %s "$@"\n' "$t" "$SHIM/log" "$(command -v "$t")" >"$SHIM/$t"; chmod +x "$SHIM/$t"
done
MANY="$TMP/many"; mkdir -p "$MANY/skills/s" "$MANY/bootstrap" "$MANY/scripts"
for i in $(seq 1 60); do printf '# page\n\ngit status\n' >"$MANY/skills/s/$i.md"; done
: >"$SHIM/log"; out="$(PATH="$SHIM:$PATH" bash "$CHECK" "$MANY" 2>&1)"; rc=$?
n="$(wc -l <"$SHIM/log" | tr -d ' ')"
{ [ "$rc" = 0 ] && [ "$n" -ge 1 ] && [ "$n" -le 30 ]; } && ok "60 files without a worktree command start $n processes" || bad "60 files: rc=$rc, started $n external processes, want 1 to 30; $out"
[ "$fails" = 0 ] && echo "all passed" || { echo "$fails failed"; exit 1; }
